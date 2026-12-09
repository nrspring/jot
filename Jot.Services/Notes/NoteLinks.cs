using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.Services.Notes;

/// <summary>
/// Finds the files of a project that a <c>[[link]]</c> or <c>![[embed]]</c> in a note names. A link names a note by its title,
/// as it is listed ("Cabinet layout"), or by its file name ("cabinet-layout"); other files by their file name. When the
/// project has more than one, the one nearest the note holding the link is used, and the name can start with folders
/// ("Kitchen/Cabinet layout") to say which.
/// </summary>
public sealed class NoteLinks(IProjectContentService content, string projectPath)
{
    /// <summary>A file a link leads to.</summary>
    /// <param name="RelativePath">Where it is, relative to the project folder.</param>
    /// <param name="Title">What it is called: a note's title, otherwise its file name.</param>
    public sealed record Target(string RelativePath, string Title, FileKind Kind);

    private sealed record Item(Target Target, string[] FolderNames, string[] FolderTitles, string FileName);

    private const int MaxDepth = 12;

    private List<Item>? _items;

    /// <summary>Forgets what was found, because notes were added, renamed, moved or retitled.</summary>
    public void Invalidate() => _items = null;

    /// <summary>The file a link names, or null when there isn't one.</summary>
    /// <param name="name">The link's text before any "#heading" or "|label".</param>
    /// <param name="fromFolder">The folder of the note holding the link, relative to the project folder.</param>
    public Target? Find(string name, string fromFolder)
    {
        var segments = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
            return null;

        var wanted = segments[^1];
        var folders = segments[..^1];
        var from = fromFolder.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

        Item? best = null;
        var bestScore = (-1, 0);
        foreach (var item in Items())
        {
            if (!Names(item, wanted) || !InFolders(item, folders))
                continue;

            var score = (Shared(item.FolderNames, from), -item.FolderNames.Length);
            if (score.CompareTo(bestScore) > 0)
            {
                best = item;
                bestScore = score;
            }
        }

        return best?.Target;
    }

    /// <summary>"Note#Heading|text" into its three parts. A note whose title has a "#" in it, "Test Note #1", is taken whole when there is one.</summary>
    public (string Name, string? Heading, string? Label) Split(string inner, string fromFolder)
    {
        string? label = null;
        var bar = inner.IndexOf('|');
        if (bar >= 0)
        {
            label = inner[(bar + 1)..].Trim();
            // In a table the bar is written escaped.
            inner = inner[..bar].TrimEnd('\\');
            if (label.Length == 0)
                label = null;
        }

        if (Find(inner.Trim(), fromFolder) is not null)
            return (inner.Trim(), null, label);

        string? heading = null;
        var hash = inner.IndexOf('#');
        if (hash >= 0)
        {
            heading = inner[(hash + 1)..].Trim();
            inner = inner[..hash];
            if (heading.Length == 0)
                heading = null;
        }

        return (inner.Trim(), heading, label);
    }

    /// <summary>The folders a file is in, by the names they have on disk and by the names they are listed by.</summary>
    public (string[] Names, string[] Titles) FoldersOf(Target target) =>
        Items().FirstOrDefault(x => x.Target.RelativePath.Equals(target.RelativePath, StringComparison.OrdinalIgnoreCase)) is { } item
            ? (item.FolderNames, item.FolderTitles)
            : ([], []);

    /// <summary>Every note of the project, by title.</summary>
    public IReadOnlyList<Target> Notes() => Items()
        .Where(x => x.Target.Kind == FileKind.Note)
        .Select(x => x.Target)
        .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>Every file of the project, notes first, each kind by title.</summary>
    public IReadOnlyList<Target> Files() => Items()
        .Select(x => x.Target)
        .OrderBy(x => x.Kind != FileKind.Note)
        .ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>A note's text, or null when it can't be read.</summary>
    public string? Read(Target target) =>
        content.ReadFile(projectPath, target.RelativePath).Text;

    private static bool Names(Item item, string wanted)
    {
        var stem = Path.GetFileNameWithoutExtension(item.FileName);
        if (item.Target.Kind == FileKind.Note)
            return item.Target.Title.Equals(wanted, StringComparison.CurrentCultureIgnoreCase)
                || stem.Equals(wanted, StringComparison.CurrentCultureIgnoreCase)
                || item.FileName.Equals(wanted, StringComparison.CurrentCultureIgnoreCase);

        return item.FileName.Equals(wanted, StringComparison.CurrentCultureIgnoreCase)
            || stem.Equals(wanted, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>True when the file is in folders ending with the ones the link names.</summary>
    private static bool InFolders(Item item, string[] folders)
    {
        if (folders.Length > item.FolderNames.Length)
            return false;

        var offset = item.FolderNames.Length - folders.Length;
        for (var i = 0; i < folders.Length; i++)
        {
            if (!folders[i].Equals(item.FolderNames[offset + i], StringComparison.CurrentCultureIgnoreCase)
                && !folders[i].Equals(item.FolderTitles[offset + i], StringComparison.CurrentCultureIgnoreCase))
                return false;
        }

        return true;
    }

    /// <summary>How many folders, from the project folder down, two places have in common.</summary>
    private static int Shared(string[] a, string[] b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && a[n].Equals(b[n], StringComparison.OrdinalIgnoreCase))
            n++;

        return n;
    }

    private List<Item> Items()
    {
        if (_items is null)
        {
            var items = new List<Item>();
            Walk(string.Empty, [], [], items, 0);
            _items = items;
        }

        return _items;
    }

    private void Walk(string folder, string[] names, string[] titles, List<Item> items, int depth)
    {
        foreach (var entry in content.List(projectPath, folder).Entries)
        {
            if (entry.IsFolder)
            {
                if (depth < MaxDepth)
                    Walk(entry.RelativePath, [.. names, entry.Name], [.. titles, entry.DisplayName], items, depth + 1);

                continue;
            }

            items.Add(new Item(new Target(entry.RelativePath, entry.DisplayName, FileKinds.Of(entry.Name)), names, titles, entry.Name));
        }
    }
}
