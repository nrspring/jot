using System.Text.RegularExpressions;
using Jot.Services.Notes;
using Jot.Services.Projects.Interfaces;

namespace Jot.Services.Projects.Implementations;

/// <summary>
/// Keeps the links between a project's files working when files or folders are moved or renamed. Make it before the move,
/// to note where each <c>[[link]]</c> leads, and call <see cref="After"/> once the files are in their new places. Only
/// links that would now lead somewhere else, or nowhere, are rewritten. Code is left as written.
/// </summary>
internal sealed partial class MovedLinks
{
    // "[[Note]]", "[[Folder/Note#Heading|text]]" and "![[picture.png]]".
    [GeneratedRegex(@"(?<=\[\[)[^\]\r\n]+(?=\]\])")]
    private static partial Regex WikiLink();

    // What "[text](link)" and "![alt](link)" lead to, and "[name]: link" on a line of its own. A link can be in "<>".
    [GeneratedRegex(@"(?<=\]\(|^ {0,3}\[(?!\^)[^\]]+\]:[ \t]+)(?:<(?<angle>[^<>]+)>|(?<plain>[^)\s<>]+))")]
    private static partial Regex FileLink();

    /// <summary>Where a <c>[[link]]</c> led before the move, and the folders of what it led to.</summary>
    private sealed record Led(NoteLinks.Target Target, string[] Names, string[] Titles);

    private readonly IProjectContentService _content;
    private readonly string _projectPath;
    private readonly string _root;
    private readonly List<string> _notes;

    /// <summary>For each note, by where it was: what its links lead to, by what is written between the brackets.</summary>
    private readonly Dictionary<string, Dictionary<string, Led>> _led = new(StringComparer.OrdinalIgnoreCase);

    private MovedLinks(IProjectContentService content, string projectPath, string root, List<string> notes)
    {
        _content = content;
        _projectPath = projectPath;
        _root = root;
        _notes = notes;
    }

    public static MovedLinks Before(IProjectContentService content, string projectPath, string root)
    {
        var moved = new MovedLinks(content, projectPath, root, ProjectContentService.NotesOf(root) ?? []);
        var links = new NoteLinks(content, projectPath);
        foreach (var note in moved._notes)
        {
            if (content.ReadFile(projectPath, Path.GetRelativePath(root, note)).Text is not { } text || !text.Contains("[[", StringComparison.Ordinal))
                continue;

            var folder = Path.GetDirectoryName(Path.GetRelativePath(root, note)) ?? string.Empty;
            var led = new Dictionary<string, Led>(StringComparer.Ordinal);
            foreach (Match link in WikiLink().Matches(text))
            {
                var name = links.Split(link.Value, folder).Name;
                if (links.Find(name, folder) is not { } target)
                    continue;

                var (names, titles) = links.FoldersOf(target);
                led[link.Value] = new Led(target, names, titles);
            }

            if (led.Count > 0)
                moved._led[note] = led;
        }

        return moved;
    }

    /// <param name="moves">What has moved, from where to where, as full paths. A folder takes what is in it.</param>
    /// <returns>What was done, to tell the user, or null when no link needed changing.</returns>
    public string? After(params (string From, string To)[] moves)
    {
        string Now(string path)
        {
            foreach (var (from, to) in moves)
            {
                if (path.Equals(from, StringComparison.OrdinalIgnoreCase) || path.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return to + path[from.Length..];
            }

            return path;
        }

        var links = new NoteLinks(_content, _projectPath);
        var updated = 0;
        var failed = 0;
        foreach (var was in _notes)
        {
            var note = Now(was);
            var relative = Path.GetRelativePath(_root, note);
            var file = _content.ReadFile(_projectPath, relative);
            if (file.Text is null)
                continue;

            var text = file.Text.Replace("\r\n", "\n");
            var folder = Path.GetDirectoryName(relative) ?? string.Empty;
            var led = _led.GetValueOrDefault(was);
            var lost = false;
            var changed = NoteTitles.OutsideCode(text, part =>
            {
                if (led is not null)
                    part = WikiLink().Replace(part, m => Rename(m.Value));

                return FileLink().Replace(part, m => Repoint(m, Path.GetDirectoryName(was)!, Path.GetDirectoryName(note)!, Now));
            });

            // A "[[link]]" that no longer leads where it did is given the folders, or loses those that are wrong.
            string Rename(string inner)
            {
                if (!led!.TryGetValue(inner, out var before))
                    return inner;

                var wanted = Now(Path.Combine(_root, before.Target.RelativePath));
                bool Leads(string name) => links.Find(name, folder) is { } found
                    && Path.Combine(_root, found.RelativePath).Equals(wanted, StringComparison.OrdinalIgnoreCase);

                // As it was read before the move, since what it names may not be found now.
                var written = Written(inner, before);
                if (Leads(written))
                    return inner;

                var at = inner.IndexOf(written, StringComparison.Ordinal);
                var target = new NoteLinks.Target(Path.GetRelativePath(_root, wanted), before.Target.Title, before.Target.Kind);
                if (at >= 0 && Candidates(written, before, links.FoldersOf(target)).FirstOrDefault(Leads) is { } name)
                    return inner[..at] + name + inner[(at + written.Length)..];

                lost = true;
                return inner;
            }

            if (changed != text)
            {
                if (_content.WriteFile(_projectPath, relative, changed, file.LastWriteUtc).Succeeded)
                    updated++;
                else
                    lost = true;
            }

            if (lost)
                failed++;
        }

        var said = updated switch { 0 => null, 1 => "Updated the links in 1 note.", _ => $"Updated the links in {updated} notes." };
        if (failed > 0)
            said = (said is null ? string.Empty : said + " ") + $"Jot couldn't update every link in {failed} note{(failed == 1 ? "" : "s")}.";

        return said;
    }

    /// <summary>The name in a link, without its "#heading" and "|text". A title with a "#" of its own is kept whole.</summary>
    private static string Written(string inner, Led before)
    {
        var bar = inner.IndexOf('|');
        var name = (bar < 0 ? inner : inner[..bar].TrimEnd('\\')).Trim();
        var last = name[(name.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
        var file = Path.GetFileName(before.Target.RelativePath);
        var whole = new[] { before.Target.Title, file, Path.GetFileNameWithoutExtension(file) }
            .Any(x => x.Equals(last, StringComparison.CurrentCultureIgnoreCase));
        var hash = name.IndexOf('#');
        return whole || hash < 0 ? name : name[..hash].TrimEnd();
    }

    /// <summary>Other ways to write a link, the nearest to how it was written first.</summary>
    private static IEnumerable<string> Candidates(string written, Led before, (string[] Names, string[] Titles) now)
    {
        var parts = written.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var last = parts[^1];
        var depth = parts.Length - 1;

        // Folders written by their titles stay written by them.
        var offset = before.Titles.Length - depth;
        var byTitle = depth > 0 && offset >= 0
            && Enumerable.Range(0, depth).All(i => parts[i].Equals(before.Titles[offset + i], StringComparison.CurrentCultureIgnoreCase))
            && Enumerable.Range(0, depth).Any(i => !parts[i].Equals(before.Names[offset + i], StringComparison.Ordinal));
        var folders = byTitle && !now.Titles.Any(x => x.AsSpan().ContainsAny("[]|#/\\")) ? now.Titles : now.Names;

        if (depth > 0 && folders.Length > 0)
            yield return string.Join('/', [.. folders[^Math.Min(depth, folders.Length)..], last]);

        yield return last;

        for (var count = 1; count <= folders.Length; count++)
            yield return string.Join('/', [.. folders[^count..], last]);
    }

    /// <summary>A link to a file by its path, made to lead to it from where the note and the file are now.</summary>
    private static string Repoint(Match m, string oldFolder, string newFolder, Func<string, string> now)
    {
        var angle = m.Groups["angle"].Success;
        var link = angle ? m.Groups["angle"].Value : m.Groups["plain"].Value;

        // Web and mail addresses, places in the same note, and paths from the top of a disk aren't the project's to move.
        if (link.StartsWith('#') || link.StartsWith('/') || link.StartsWith('\\') || link.Contains(':'))
            return m.Value;

        var end = link.IndexOfAny(['#', '?']);
        var path = end < 0 ? link : link[..end];
        var rest = end < 0 ? string.Empty : link[end..];
        if (path.Length == 0)
            return m.Value;

        var written = Uri.UnescapeDataString(path);
        if (written.Contains('\0'))
            return m.Value;

        var target = now(Path.TrimEndingDirectorySeparator(Path.GetFullPath(written, oldFolder)));
        if (Path.TrimEndingDirectorySeparator(Path.GetFullPath(written, newFolder)).Equals(target, StringComparison.OrdinalIgnoreCase)
            || !(File.Exists(target) || Directory.Exists(target)))
            return m.Value;

        var parts = Path.GetRelativePath(newFolder, target).Split(['/', '\\']);
        var relative = string.Join('/', angle ? parts : parts.Select(x => x is "." or ".." ? x : Uri.EscapeDataString(x)));
        return angle ? $"<{relative}{rest}>" : relative + rest;
    }
}
