using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Services.Notes;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>
    /// Saves a picture put into the open note and gives the Markdown that shows it, or null if it couldn't be saved (the
    /// reason is shown on the page) or the document isn't a note.
    /// </summary>
    /// <param name="name">The name of the file it came from, when it came from one.</param>
    public string? AddPicture(byte[] picture, string? name = null)
    {
        if (DocumentPath is not { } path || !IsMarkdownDocument)
            return null;

        var result = content.SaveImage(Project.Path, path, picture, name);
        if (!result.Succeeded)
        {
            ShowToast(result.Reason ?? "Jot couldn't save the picture.");
            return null;
        }

        return NoteInserts.Picture(name is null ? "image" : Path.GetFileNameWithoutExtension(name), result.RelativeLink!);
    }

    /// <summary>Copies picture files from anywhere on this computer into the open note's folder and gives the Markdown for each that could be.</summary>
    public IReadOnlyList<string> AddPictureFiles(IEnumerable<string> paths)
    {
        var added = new List<string>();
        foreach (var path in paths)
        {
            if (AddPictureFile(path) is { } markdown)
                added.Add(markdown);
        }

        return added;
    }

    public string? AddPictureFile(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            // Avoid loading oversized files into memory.
            if (new FileInfo(path).Length <= 100 * 1024 * 1024)
                return AddPicture(File.ReadAllBytes(path), name);

            ShowToast($"\"{name}\" is too large to add to a note.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast($"Jot couldn't read \"{name}\": {ex.Message}");
        }

        return null;
    }

    public string? AddAttachment(string sourcePath)
    {
        if (DocumentPath is not { } path || !IsMarkdownDocument)
            return null;

        var result = content.SaveAttachment(Project.Path, path, sourcePath);
        if (result.SavedPath is not { } savedPath)
        {
            ShowToast(result.Reason ?? "Jot couldn't attach the file.");
            return null;
        }

        return NoteInserts.FileLink(path, Path.GetRelativePath(Project.Path, savedPath), Path.GetFileName(sourcePath));
    }

    /// <summary>The files a link typed into the open note can lead to: all of the project's, except this one.</summary>
    public IReadOnlyList<NoteLinks.Target> FilesToLink() => new NoteLinks(content, Project.Path).Files()
        .Where(x => !x.RelativePath.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase))
        .ToList();

    /// <summary>The Markdown for a link from the open note to a file of the project: "[[Note]]" for a note, where that finds it.</summary>
    public string LinkToFile(NoteLinks.Target target, string words)
    {
        var from = DocumentPath ?? string.Empty;
        if (target.Kind == FileKind.Note)
        {
            // By title alone if that leads to this note, or with its folders if another of that title is nearer.
            var links = new NoteLinks(content, Project.Path);
            var folder = Path.GetDirectoryName(from) ?? string.Empty;
            var folders = (Path.GetDirectoryName(target.RelativePath) ?? string.Empty).Replace('\\', '/');
            var name = new[] { target.Title, folders.Length == 0 ? target.Title : $"{folders}/{target.Title}" }
                .FirstOrDefault(x => links.Find(x, folder)?.RelativePath == target.RelativePath);
            if (name is not null && NoteInserts.NoteLink(name, words) is { } link)
                return link;
        }

        return NoteInserts.FileLink(from, target.RelativePath, words.Length > 0 ? words : target.Title);
    }

    /// <summary>The files of the pictures some of the open note's Markdown shows, where they are in the project.</summary>
    public IReadOnlyList<string> PictureFiles(string markdown)
    {
        if (DocumentPath is null || !markdown.Contains("![", StringComparison.Ordinal))
            return [];

        var root = Path.GetFullPath(Project.Path) + Path.DirectorySeparatorChar;
        var folder = DocumentFolderPath;
        var files = new List<string>();
        foreach (Match match in ShownPicture().Matches(markdown))
        {
            string? path = null;
            if (match.Groups["link"].Success)
            {
                var link = match.Groups["link"].Value;
                if (!link.Contains(':'))
                    path = Path.GetFullPath(Uri.UnescapeDataString(link), folder);
            }
            else if (Links().Find(match.Groups["name"].Value, Path.GetDirectoryName(DocumentPath) ?? string.Empty) is { Kind: FileKind.Image } target)
            {
                path = Path.GetFullPath(Path.Combine(Project.Path, target.RelativePath));
            }

            if (path is not null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                files.Add(path);
        }

        return files;
    }

    // "![words](link)" and "![[name]]".
    [GeneratedRegex(@"!\[[^\]]*\]\((?<link>[^)\s]+)\)|!\[\[(?<name>[^\]|#\\]+)[^\]]*\]\]")]
    private static partial Regex ShownPicture();

    /// <summary>The text as the formatted view draws it. Notes it links to or shows are looked up afresh each time, so it always matches what is in the project.</summary>
    private string ForDisplay(string text) =>
        NoteMarkdown.ForDisplay(text, Links(), DocumentPath ?? string.Empty);

    /// <summary>Text of the open note as it goes into an exported page.</summary>
    public string ForExport(string text) =>
        NoteMarkdown.ForExport(text, Links(), DocumentPath ?? string.Empty);

    /// <summary>
    /// How long what <see cref="NoteLinks"/> found is kept. It is dropped sooner whenever Jot adds, renames, moves, deletes or
    /// retitles something, or reads the tree again, and when the window is brought back to the front; this is only for
    /// changes that Jot can't see, such as another tab of the same project.
    /// </summary>
    private static readonly TimeSpan LinksKeptFor = TimeSpan.FromSeconds(10);

    private NoteLinks? _links;
    private DateTime _linksMadeAt;

    /// <summary>
    /// The finder of the project's files that links name. Listing the project's folders is the costly part of drawing a note
    /// that has links, or a table with pictures, so one finder is kept and used until something changes.
    /// </summary>
    private NoteLinks Links()
    {
        if (_links is null || DateTime.UtcNow - _linksMadeAt > LinksKeptFor)
        {
            _links = new NoteLinks(content, Project.Path);
            _linksMadeAt = DateTime.UtcNow;
        }

        return _links;
    }

    /// <summary>Drops what the finder has found, because the project's files or their titles have changed.</summary>
    private void ForgetLinks() => _links = null;

    /// <summary>The notes a link typed into the open note can lead to: all of the project's, except this one.</summary>
    public IReadOnlyList<NoteLinks.Target> NotesToLink() => new NoteLinks(content, Project.Path).Notes()
        .Where(x => !x.RelativePath.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase))
        .ToList();

    /// <summary>The text as the formatted view draws it.</summary>
    [ObservableProperty]
    private string renderedText = string.Empty;

    /// <summary>Where the open document is, so pictures in a note can be found relative to it.</summary>
    public string DocumentFolderPath =>
        DocumentPath is null ? string.Empty : Path.GetDirectoryName(Path.Combine(Project.Path, DocumentPath)) ?? string.Empty;

    /// <summary>
    /// Opens a link clicked in a note. Project files open in Jot, and web or mail links open in their system apps.
    /// </summary>
    [RelayCommand]
    public void OpenLink(object? target)
    {
        var text = target?.ToString();
        if (string.IsNullOrWhiteSpace(text))
            return;

        // The box of a "- [ ]" item, which is drawn as a link so that it can be clicked.
        if (text.StartsWith(NoteMarkdown.TaskLinkPrefix, StringComparison.Ordinal))
        {
            if (int.TryParse(text.AsSpan(NoteMarkdown.TaskLinkPrefix.Length), out var line))
                _ = ToggleTaskAsync(line);

            return;
        }

        // A link to another file beside the note ("other.md", "../plans/quote.pdf") opens that file here.
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            if (DocumentPath is not null && !text.StartsWith('#'))
            {
                var withoutPlace = text.Split('#', 2)[0].Split('?', 2)[0];
                OpenProjectFile(Path.GetFullPath(Path.Combine(DocumentFolderPath, Uri.UnescapeDataString(withoutPlace))));
            }

            return;
        }

        if (uri.IsFile)
        {
            OpenProjectFile(uri.LocalPath);
            return;
        }

        if (uri.Scheme is not ("http" or "https" or "mailto"))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowToast($"Jot couldn't open that link: {ex.Message}");
        }
    }

    /// <summary>Ticks or unticks a task clicked in the formatted view, and saves the note at once.</summary>
    private async Task ToggleTaskAsync(int line)
    {
        if (!IsRenderedView || NoteMarkdown.ToggleTask(DocumentText, line) is not { } changed)
            return;

        DocumentText = changed;
        await TrySaveAsync(force: false);
    }

    /// <summary>Opens a file that a search found, as if it had been chosen in the list.</summary>
    public void OpenFoundFile(string relativePath)
    {
        if (File.Exists(Path.Combine(Project.Path, relativePath)) && FindNode(relativePath) is { } node)
            SelectedNode = node;
        else
            ShowToast($"\"{Path.GetFileName(relativePath)}\" is no longer there.");
    }

    /// <summary>Words a search found in a file, which the view is to show once that file is on screen, and then forget.</summary>
    public (string Path, IReadOnlyList<string> Words)? WordsToShow { get; private set; }

    public event EventHandler? ShowWordsRequested;

    public void ShowWords(string relativePath, IReadOnlyList<string> words)
    {
        WordsToShow = (relativePath, words);
        ShowWordsRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ForgetWordsToShow() => WordsToShow = null;

    /// <summary>
    /// Opens a file of this project that a link in a note or page leads to, as if it had been chosen in the list. A link
    /// that leads out of the project, or to nothing, is explained rather than followed.
    /// </summary>
    public void OpenProjectFile(string fullPath)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Project.Path));
        var name = Path.GetFileName(fullPath);
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            ShowToast($"That link leads to \"{name}\", outside this project, so Jot doesn't open it.");
            return;
        }

        if (!File.Exists(fullPath))
        {
            ShowToast($"That link leads to \"{name}\", which isn't there.");
            return;
        }

        var relative = Path.GetRelativePath(root, fullPath);
        if (FindNode(relative) is { } node)
            SelectedNode = node;
        else if (IsNoteAttachment(root, fullPath))
            _ = OpenAttachmentAsync(relative, name);
        else
            ShowToast($"\"{name}\" isn't one of the files Jot lists, so it can't be opened here.");
    }

    private static bool IsNoteAttachment(string root, string fullPath)
    {
        var file = new FileInfo(fullPath);
        var folder = file.Directory;
        if (folder is null || !folder.Name.EndsWith(ProjectContentService.AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase))
            return false;

        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        try
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return false;

            while (folder is not null && !folder.FullName.Equals(root, comparison))
            {
                if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    return false;

                folder = folder.Parent;
            }

            return folder is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task OpenAttachmentAsync(string path, string name)
    {
        var from = DocumentPath;
        if (path.Equals(from, StringComparison.OrdinalIgnoreCase) || !await TrySaveAsync(force: false) || DocumentPath != from)
            return;

        PageError = null;
        OpenDocument(path, name);
        RestoreSelection();
    }
}
