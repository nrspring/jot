using System.Text;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.Services.Search;

/// <summary>
/// Searches every project: their names, the titles and names of their files, and the text of notes and other text files.
/// A file matches when each word is somewhere in it, whatever the capitals. Nothing is indexed: the files are read as
/// they are searched.
/// </summary>
public sealed class ProjectSearch(IProjectContentService content)
{
    /// <summary>The most results given. Past this the words are too common to be worth listing.</summary>
    public const int MaxResults = 200;

    private const int SnippetLength = 160;

    /// <summary>How much of a long line is kept in front of what matched.</summary>
    private const int SnippetLead = 40;

    private sealed record Candidate(ProjectInfo Project, FileInfo File, string[] Folder);

    /// <summary>The words of a search. Words in quotes stay together, and are looked for as typed.</summary>
    public static IReadOnlyList<string> Terms(string? query)
    {
        var terms = new List<string>();
        var term = new StringBuilder();
        var quoted = false;

        void End()
        {
            if (term.ToString().Trim() is { Length: > 0 } whole)
                terms.Add(whole);

            term.Clear();
        }

        foreach (var c in query ?? string.Empty)
        {
            if (c == '"')
            {
                End();
                quoted = !quoted;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
                End();
            else
                term.Append(c);
        }

        End();
        return terms.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Searches, giving each result to <paramref name="found"/> as it turns up, already in order: projects by name, then
    /// files whose title or name matches, then files whose text does, each with the latest changed first.
    /// </summary>
    public SearchSummary Run(IReadOnlyList<ProjectInfo> projects, string query, Action<SearchHit> found, CancellationToken cancel = default)
    {
        var terms = Terms(query);
        var count = 0;
        var stopped = false;
        var onlineOnly = 0;
        if (terms.Count == 0)
            return new SearchSummary(0, false, 0);

        void Give(SearchHit hit)
        {
            if (count == MaxResults)
            {
                stopped = true;
                return;
            }

            count++;
            found(hit);
        }

        foreach (var project in projects)
        {
            if (terms.All(x => Has(project.Name, x) || Has(project.FolderName, x)))
                Give(new SearchHit(project, null, Mark(project.Name, terms), [], []));
        }

        var files = projects.SelectMany(x => FilesOf(x, cancel)).OrderByDescending(x => x.File.LastWriteTimeUtc).ToList();

        // Names first, which is quick: only the matching files and the first lines of notes are read.
        var rest = new List<(Candidate Candidate, string Title)>();
        foreach (var candidate in files)
        {
            cancel.ThrowIfCancellationRequested();
            if (stopped)
                break;

            var file = candidate.File;
            var isNote = FileKinds.Of(file.Name) == FileKind.Note;
            var online = IsOnlineOnly(file);

            // Reading a file that is only online would download it.
            var title = !isNote ? file.Name
                : (online ? null : ProjectContentService.ReadNoteHeading(file)) ?? Path.GetFileNameWithoutExtension(file.Name);

            // A note's ".md" isn't part of its name, or searching for "md" would find every note.
            var name = isNote ? Path.GetFileNameWithoutExtension(file.Name) : file.Name;
            if (terms.All(x => Has(title, x) || Has(name, x)))
                Give(Hit(candidate, title, online ? null : TextOf(candidate), terms));
            else if (online && HasText(file))
                onlineOnly++;
            else if (!online)
                rest.Add((candidate, title));
        }

        // Then what is in them.
        foreach (var (candidate, title) in rest)
        {
            cancel.ThrowIfCancellationRequested();
            if (stopped)
                break;

            if (TextOf(candidate) is { } text
                && terms.All(x => Has(title, x) || Has(Path.GetFileNameWithoutExtension(candidate.File.Name), x) || Has(text, x)))
                Give(Hit(candidate, title, text, terms));
        }

        return new SearchSummary(count, stopped, onlineOnly);
    }

    private static SearchHit Hit(Candidate candidate, string title, string? text, IReadOnlyList<string> terms) =>
        new(candidate.Project, Path.GetRelativePath(candidate.Project.Path, candidate.File.FullName), Mark(title, terms), candidate.Folder,
            text is null ? [] : Snippet(text, title, terms));

    /// <summary>Notes and other text files. Pictures, PDFs, workbooks and web pages are found by name only.</summary>
    private static bool HasText(FileInfo file) => FileKinds.Of(file.Name) is FileKind.Note or FileKind.Text;

    /// <summary>A file's text, or null when it has none to search: not a text file, too large to show, or unreadable.</summary>
    private string? TextOf(Candidate candidate) =>
        HasText(candidate.File)
            ? content.ReadFile(candidate.Project.Path, Path.GetRelativePath(candidate.Project.Path, candidate.File.FullName)).Text
            : null;

    /// <summary>True for a file that a sync service, such as OneDrive, keeps online and fetches when it is read.</summary>
    private static bool IsOnlineOnly(FileInfo file)
    {
        // Windows' "offline", "recall on open" and "recall on data access". The last two have no names in .NET.
        const int onlineOnly = (int)FileAttributes.Offline | 0x40000 | 0x400000;
        return ((int)file.Attributes & onlineOnly) != 0;
    }

    /// <summary>Every file of a project that its list would show. Links to elsewhere aren't followed.</summary>
    private static IEnumerable<Candidate> FilesOf(ProjectInfo project, CancellationToken cancel)
    {
        var folders = new Stack<(DirectoryInfo Folder, string[] Titles)>();
        folders.Push((new DirectoryInfo(project.Path), []));

        while (folders.TryPop(out var next))
        {
            cancel.ThrowIfCancellationRequested();
            var (folder, titles) = next;
            var files = new List<Candidate>();
            try
            {
                foreach (var item in folder.EnumerateFileSystemInfos())
                {
                    if (ProjectContentService.IsHidden(item) || ProjectContentService.IsSettingsFile(item, isRoot: titles.Length == 0)
                        || (item.Attributes.HasFlag(FileAttributes.ReparsePoint) && item.LinkTarget is not null))
                        continue;

                    if (item is DirectoryInfo inner)
                        folders.Push((inner, [.. titles, ProjectContentService.ReadDisplayName(inner)]));
                    else
                        files.Add(new Candidate(project, (FileInfo)item, titles));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A folder that can't be read is passed over: the rest are still worth searching.
            }

            foreach (var file in files)
                yield return file;
        }
    }

    /// <summary>
    /// Where to go in an opened file: the first of its pieces (lines, or blocks as they are drawn) with most of the words
    /// in it, and the first of the words there. A heading that only repeats the title is at the top anyway, so it is
    /// passed over. Null when the words are nowhere else.
    /// </summary>
    public static (int Piece, int Start, int Length)? Spot(IReadOnlyList<string> pieces, string title, IReadOnlyList<string> terms)
    {
        (int Piece, int Start, int Length)? spot = null;
        var most = 0;
        var first = true;
        for (var i = 0; i < pieces.Count && most < terms.Count; i++)
        {
            var piece = pieces[i];
            if (piece.Trim().Length == 0)
                continue;

            var isTitle = first && piece.Trim().TrimStart('#').Trim().Equals(title, StringComparison.OrdinalIgnoreCase);
            first = false;
            var matches = isTitle ? 0 : terms.Count(x => Has(piece, x));
            if (matches <= most)
                continue;

            most = matches;
            var word = terms.Where(x => Has(piece, x)).MinBy(x => piece.IndexOf(x, StringComparison.OrdinalIgnoreCase))!;
            spot = (i, piece.IndexOf(word, StringComparison.OrdinalIgnoreCase), word.Length);
        }

        return spot;
    }

    private static bool Has(string text, string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>The line with most of the words in it, other than the heading that is already shown as the title.</summary>
    private static IReadOnlyList<MatchRun> Snippet(string text, string title, IReadOnlyList<string> terms)
    {
        string? best = null;
        var most = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = WithoutMarks(raw);
            if (line.Length == 0 || (raw.StartsWith("# ", StringComparison.Ordinal) && line == title))
                continue;

            var matches = terms.Count(x => Has(line, x));
            if (matches > most)
            {
                best = line;
                most = matches;
                if (most == terms.Count)
                    break;
            }
        }

        if (best is null)
            return [];

        if (best.Length > SnippetLength)
        {
            var first = terms.Select(x => best.IndexOf(x, StringComparison.OrdinalIgnoreCase)).Where(x => x >= 0).Min();
            var start = Math.Clamp(first - SnippetLead, 0, best.Length - SnippetLength);
            best = (start > 0 ? "…" : string.Empty) + best.Substring(start, SnippetLength).Trim()
                + (start + SnippetLength < best.Length ? "…" : string.Empty);
        }

        return Mark(best, terms);
    }

    /// <summary>A line without the marks that start a heading, a quote, a list or a task: they say nothing here.</summary>
    private static string WithoutMarks(string line)
    {
        line = line.Trim().TrimStart('#', '>').Trim();
        if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("+ ", StringComparison.Ordinal))
            line = line[2..].TrimStart();

        if (line.StartsWith("[ ] ", StringComparison.Ordinal) || line.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
            line = line[4..].TrimStart();

        return line;
    }

    /// <summary>Cuts a line where it matches and where it doesn't.</summary>
    private static IReadOnlyList<MatchRun> Mark(string text, IReadOnlyList<string> terms)
    {
        var matched = new bool[text.Length];
        foreach (var term in terms)
        {
            for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, at + 1, StringComparison.OrdinalIgnoreCase))
                Array.Fill(matched, true, at, term.Length);
        }

        var runs = new List<MatchRun>();
        var from = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && matched[i] == matched[from])
                continue;

            runs.Add(new MatchRun(text[from..i], matched[from]));
            from = i;
        }

        return runs;
    }
}
