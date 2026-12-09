using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.Models;
using Jot.Mvvm.Support.Constants;
using Jot.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Plugins;
using Jot.Services.Notes;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Support;
using Jot.Services.Projects;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

/// <summary>
/// An open project: its folders and files as a tree on the left, and the open
/// document on the right. Each project tab has its own.
/// </summary>
public partial class ProjectViewModel(ISendMessage mainWindow, ProjectInfo project, IProjectContentService content, IProjectService projectService, IPluginDispatcher plugins, IPluginCatalog pluginCatalog) : PageViewModel(mainWindow)
{
    private FolderNode _root = null!;

    /// <summary>True while the tree's selection is being set from code, so it isn't handled twice.</summary>
    private bool _selecting;

    public ProjectInfo Project { get; private set; } = project;

    public string Name => Project.Name;

    /// <summary>False for a second tab on a project, which doesn't ask again about folders added outside Jot.</summary>
    public bool LooksForNewFolders { get; init; } = true;

    /// <summary>Takes the project's new name, given in this tab or another one on it.</summary>
    public void FollowRename(string newName)
    {
        if (newName == Project.Name)
            return;

        Project = Project with { Name = newName };
        OnPropertyChanged(nameof(Name));
        _root.Name = newName;
        UpdateDocumentLocation();
    }

    #region Renaming the project

    /// <summary>True while the title is a text box.</summary>
    [ObservableProperty]
    private bool isRenaming;

    [ObservableProperty]
    private string renameText = string.Empty;

    /// <summary>Why the new name was refused, shown under the box.</summary>
    [ObservableProperty]
    private string? renameError;

    /// <summary>Turns the title into a text box holding the current name.</summary>
    [RelayCommand]
    public void BeginRename()
    {
        RenameText = Project.Name;
        RenameError = null;
        IsRenaming = true;
    }

    [RelayCommand]
    public void CancelRename()
    {
        IsRenaming = false;
        RenameError = null;
    }

    /// <summary>Saves the new name. If it is refused, the box stays open with the reason.</summary>
    [RelayCommand]
    public Task CommitRename() => CommitAsync(keepOpenOnError: true);

    /// <summary>Clicking away saves too. If it is refused there is nothing to keep open, so the reason goes on the page.</summary>
    public Task EndRename() => CommitAsync(keepOpenOnError: false);

    /// <summary>True while a rename is waiting for plugins, so Enter and losing focus together don't rename twice.</summary>
    private bool _renamingProject;

    private async Task CommitAsync(bool keepOpenOnError)
    {
        // Enter closes the box, which can also end its focus; the second call finds nothing to do.
        if (!IsRenaming || _renamingProject)
            return;

        var newName = RenameText.Trim();
        if (newName == Project.Name)
        {
            CancelRename();
            return;
        }

        _renamingProject = true;
        try
        {
            var oldName = Project.Name;
            var veto = await plugins.ProjectRenamingAsync(new ProjectRenamingArgs(oldName, Project.Path, newName));
            var result = veto is null ? projectService.RenameProject(Project, newName) : OperationResult.Refused(veto.Message);
            if (!result.Succeeded)
            {
                if (keepOpenOnError)
                {
                    RenameError = result.Reason;
                }
                else
                {
                    ShowToast(result.Reason ?? "Jot couldn't rename the project.");
                    CancelRename();
                }

                return;
            }

            IsRenaming = false;
            RenameError = null;
            PageError = null;

            FollowRename(newName);

            plugins.ProjectRenamed(new ProjectRenamedArgs(newName, Project.Path, oldName));
            _ = MainWindow.SendMessage(this, AppMessageConstants.PROJECT_RENAMED, Project);
        }
        finally
        {
            _renamingProject = false;
        }
    }

    #endregion

    public string FolderPath => Project.Path;

    /// <summary>The tree's top level: just the project folder.</summary>
    [ObservableProperty]
    private ObservableCollection<FolderNode> tree = [];

    [ObservableProperty]
    private FolderNode? selectedNode;

    /// <summary>
    /// The folder that "New folder" and "New note" add to, relative to the project folder: the selected folder, or the
    /// folder holding the selected file. Empty for the project folder.
    /// </summary>
    [ObservableProperty]
    private string currentPath = string.Empty;

    #region The open document

    /// <summary>The open document's path relative to the project folder, or null when nothing is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument))]
    [NotifyPropertyChangedFor(nameof(IsDocumentEmpty))]
    private string? documentPath;

    public bool HasDocument => DocumentPath is not null;

    /// <summary>True when there is nothing to show yet, so the right side invites the user to choose a document.</summary>
    public bool IsDocumentEmpty => DocumentPath is null;

    /// <summary>The document's name: a note's title, or a file's name.</summary>
    [ObservableProperty]
    private string documentTitle = string.Empty;

    /// <summary>Where the document is, such as "Home Renovation › Kitchen".</summary>
    [ObservableProperty]
    private string documentLocation = string.Empty;

    /// <summary>
    /// The document's text. It is what the file holds until the user edits it, and then what they have typed, which is
    /// saved a moment after they stop (or at once with Save).
    /// </summary>
    [ObservableProperty]
    private string documentText = string.Empty;

    partial void OnDocumentTextChanged(string value)
    {
        IsDirty = !string.Equals(value, _savedText, StringComparison.Ordinal);
        if (IsDirty && IsEditing)
            RestartAutosave();

        // The formatted view is only drawn when it is showing, not on every keystroke.
        if (!IsEditing)
            RenderedText = ForDisplay(value);
    }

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
            try
            {
                // Not read at all if it is far too big to be taken.
                if (new FileInfo(path).Length > 100 * 1024 * 1024)
                    ShowToast($"\"{Path.GetFileName(path)}\" is too large to add to a note.");
                else if (AddPicture(File.ReadAllBytes(path), Path.GetFileName(path)) is { } markdown)
                    added.Add(markdown);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowToast($"Jot couldn't read \"{Path.GetFileName(path)}\": {ex.Message}");
            }
        }

        return added;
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
            else if (new NoteLinks(content, Project.Path).Find(match.Groups["name"].Value, Path.GetDirectoryName(DocumentPath) ?? string.Empty) is { Kind: FileKind.Image } target)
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
        NoteMarkdown.ForDisplay(text, new NoteLinks(content, Project.Path), DocumentPath ?? string.Empty);

    /// <summary>Text of the open note as it goes into an exported page.</summary>
    public string ForExport(string text) =>
        NoteMarkdown.ForExport(text, new NoteLinks(content, Project.Path), DocumentPath ?? string.Empty);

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
    /// Opens a link clicked in a note. Only web and mail links are opened: a note can hold any link, and following
    /// one to a file or program on this PC is not something a click in a document should do.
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
        else
            ShowToast($"\"{name}\" isn't one of the files Jot lists, so it can't be opened here.");
    }

    #region Stars

    /// <summary>Stars a file or folder, or takes its star away. What is starred is listed first in the folder it is in.</summary>
    public void ToggleStar(FolderNode node)
    {
        if (node.IsPlaceholder)
            return;

        var result = content.SetStarred(Project.Path, node.RelativePath, !node.IsStarred);
        if (!result.Succeeded)
        {
            ShowToast(result.Reason ?? "Jot couldn't save the star.");
            return;
        }

        // The tree is read again so the item moves to its new place in the list; what is open and selected stays so.
        RebuildTree();
        OnPropertyChanged(nameof(IsDocumentStarred));
    }

    /// <summary>The star button beside the open file's title.</summary>
    [RelayCommand]
    public void ToggleDocumentStar()
    {
        if (DocumentPath is { } path && FindNode(path, expand: false) is { } node)
            ToggleStar(node);
    }

    /// <summary>Whether the open file is starred.</summary>
    public bool IsDocumentStarred => DocumentPath is { } path && FindNode(path, expand: false)?.IsStarred == true;

    /// <summary>A star can be put on any file that is open.</summary>
    public bool CanStar => DocumentPath is not null;

    #endregion

    /// <summary>Asks for a file of the list to be opened in a tab of its own.</summary>
    public Task OpenInNewTab(FolderNode node) =>
        MainWindow.SendMessage(this, AppMessageConstants.OPEN_IN_NEW_TAB, node.RelativePath);

    /// <summary>Where a file or folder of the list is on this PC.</summary>
    public string FullPathOf(FolderNode node) => FullPathFor(node.RelativePath);

    #region Plugins

    private string FullPathFor(string relativePath) => Path.GetFullPath(Path.Combine(Project.Path, relativePath));

    private NoteArgs NoteArgsFor(string relativePath) => new(Project.Name, Project.Path, relativePath, FullPathFor(relativePath));

    private FolderArgs FolderArgsFor(string relativePath) => new(Project.Name, Project.Path, relativePath, FullPathFor(relativePath));

    /// <summary>The file plugins were last told was opened and not yet closed, so each open has a close.</summary>
    private string? _announcedNote;

    private void AnnounceNoteOpened(string relativePath)
    {
        AnnounceNoteClosed();
        _announcedNote = relativePath;
        plugins.NoteOpened(NoteArgsFor(relativePath));
    }

    private void AnnounceNoteClosed()
    {
        if (_announcedNote is not { } open)
            return;

        _announcedNote = null;
        plugins.NoteClosed(NoteArgsFor(open));
    }

    #endregion

    /// <summary>Why the document can't be shown, when it can't.</summary>
    [ObservableProperty]
    private string? documentError;

    /// <summary>The text as it is in the file, to tell whether there is anything to save.</summary>
    private string _savedText = string.Empty;

    /// <summary>When the file was last changed, when it was read or last saved by Jot, to notice if something else changed it.</summary>
    private DateTime _fileWriteUtc;

    private DispatcherTimer? _autosave;

    /// <summary>How long after the last keystroke an edit is saved.</summary>
    private static readonly TimeSpan AutosaveDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>True while the document is a text box rather than shown.</summary>
    [ObservableProperty]
    private bool isEditing;

    partial void OnIsEditingChanged(bool value)
    {
        if (!value)
            RenderedText = ForDisplay(DocumentText);

        RaiseViewState();
    }

    /// <summary>True when the text differs from what is in the file.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(SaveStatus))]
    private bool isDirty;

    /// <summary>Why the document couldn't be saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    private string? saveError;

    public bool HasSaveError => SaveError is not null;

    /// <summary>True when the file was changed outside Jot while it was open, so saving would overwrite that.</summary>
    [ObservableProperty]
    private bool isConflict;

    /// <summary>A Markdown note, which is shown formatted. Other files are shown as they are.</summary>
    public bool IsMarkdownDocument => DocumentPath?.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>True when there is a document that can be edited: not one that couldn't be read.</summary>
    public bool CanEdit => HasDocument && DocumentError is null && !IsMedia && !IsSpreadsheet && !IsHtml && !IsViewerPage;

    /// <summary>The open document is a note whose title can be changed.</summary>
    public bool CanRenameNote => IsMarkdownDocument && DocumentError is null;

    /// <summary>The title is a button that turns into a box to rename the note.</summary>
    public bool IsNoteTitleButton => CanRenameNote && !IsRenamingNote;

    /// <summary>The title is just text: the document isn't a note.</summary>
    public bool IsPlainTitle => !CanRenameNote;

    /// <summary>The Download button. A file that couldn't be drawn can still be copied out and tried elsewhere.</summary>
    public bool CanDownload => IsMedia || IsSpreadsheet || IsHtml || IsViewerPage;

    public bool IsEditorVisible => CanEdit && IsEditing;

    /// <summary>The Table button is offered while a note is being edited.</summary>
    public bool CanInsertTable => IsEditorVisible && IsMarkdownDocument;

    /// <summary>A Markdown note, shown formatted.</summary>
    public bool IsRenderedView => CanEdit && !IsEditing && IsMarkdownDocument;

    /// <summary>Some other file, shown as it is in the file.</summary>
    public bool IsPlainView => CanEdit && !IsEditing && !IsMarkdownDocument;

    /// <summary>The button that switches between editing and viewing: it names what clicking it does.</summary>
    public string ModeButtonText => !IsEditing ? "Edit" : IsMarkdownDocument ? "Preview" : "Done";

    public string SaveStatus => IsDirty ? "Unsaved changes" : string.Empty;

    private void RaiseViewState()
    {
        foreach (var property in new[] { nameof(IsMarkdownDocument), nameof(DocumentFolderPath), nameof(CanEdit), nameof(IsEditorVisible), nameof(IsRenderedView), nameof(IsPlainView), nameof(ModeButtonText), nameof(IsMedia), nameof(IsMediaView), nameof(IsSpreadsheet), nameof(HasNoViewer), nameof(IsHtml), nameof(IsHtmlView), nameof(IsHtmlVisible), nameof(IsViewerPage), nameof(CanOpenInApp), nameof(CanDownload), nameof(CanRenameNote), nameof(IsNoteTitleButton), nameof(IsPlainTitle), nameof(IsDocumentStarred), nameof(CanStar), nameof(CanInsertTable) })
            OnPropertyChanged(property);
    }

    /// <summary>Switches between editing the document and viewing it. Leaving edit mode saves.</summary>
    [RelayCommand]
    public async Task ToggleEdit()
    {
        if (IsEditing && !await TrySaveAsync(force: false))
            return;

        IsEditing = !IsEditing;
        if (IsEditing)
            EditorFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when the cursor should go into the text box, so the user can type straight away.</summary>
    public event EventHandler? EditorFocusRequested;

    [RelayCommand(CanExecute = nameof(IsDirty))]
    public Task Save() => TrySaveAsync(force: false).AsTask();

    /// <summary>After a conflict: save the text here over what changed outside Jot.</summary>
    [RelayCommand]
    public Task KeepMyVersion() => TrySaveAsync(force: true).AsTask();

    /// <summary>After a conflict: let go of the edits here and read the file as it is now.</summary>
    [RelayCommand]
    public void LoadFileAsItIs()
    {
        if (DocumentPath is { } path)
            OpenDocument(path, FindNode(path, expand: false)?.Name ?? FileLabel(path));
    }

    private void RestartAutosave()
    {
        _autosave ??= new DispatcherTimer { Interval = AutosaveDelay };
        _autosave.Tick -= OnAutosaveTick;
        _autosave.Tick += OnAutosaveTick;
        _autosave.Stop();
        _autosave.Start();
    }

    private async void OnAutosaveTick(object? sender, EventArgs e) => await TrySaveAsync(force: false, isAutosave: true);

    /// <summary>One save at a time: a save waiting for plugins must finish before the next one looks at what is unsaved.</summary>
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    /// <summary>
    /// Writes the document if it has changed, once plugins have had the chance to refuse. If it can't be, the edits stay
    /// in the text box and the reason is shown. Completes at once when no plugin is asked.
    /// </summary>
    /// <param name="force">Save even though the file was changed outside Jot.</param>
    /// <param name="isAutosave">True when Jot is saving by itself rather than because the user asked or is leaving the note.</param>
    /// <returns>False if there were changes and they could not be saved.</returns>
    private async ValueTask<bool> TrySaveAsync(bool force, bool isAutosave = false)
    {
        _autosave?.Stop();
        await _saveLock.WaitAsync();
        try
        {
            if (DocumentPath is not { } path || !IsDirty)
                return true;

            var note = NoteArgsFor(path);
            var veto = await plugins.NoteSavingAsync(new NoteSavingArgs(note.ProjectName, note.ProjectPath, note.RelativePath, note.FullPath, isAutosave));

            // While the plugins were asked the document may have been closed or read again, which leaves nothing to save.
            if (!string.Equals(DocumentPath, path, StringComparison.OrdinalIgnoreCase) || !IsDirty)
                return true;

            if (veto is not null)
            {
                SaveError = veto.Message;
                IsConflict = false;
                return false;
            }

            var result = content.WriteFile(Project.Path, path, DocumentText, force ? null : _fileWriteUtc);
            if (!result.Succeeded)
            {
                SaveError = result.Reason;
                IsConflict = result.Conflict;
                return false;
            }

            _savedText = DocumentText;
            _fileWriteUtc = result.LastWriteUtc;
            IsDirty = false;
            SaveError = null;
            IsConflict = false;
            // A picture tidied away while nothing used it comes back with the text that uses it, by an undo or a paste.
            PictureCleanup.Restore(Project.Path, _savedText);
            UpdateTitleFromFile(path);
            plugins.NoteUpdated(note);
            return true;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    /// <summary>A note is listed by its first heading, which an edit may have changed.</summary>
    private void UpdateTitleFromFile(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? string.Empty;
        var entry = content.List(Project.Path, folder).Entries
            .FirstOrDefault(x => x.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
            return;

        DocumentTitle = entry.DisplayName;
        if (FindNode(path, expand: false) is { } node)
        {
            node.Name = entry.DisplayName;
            _treeVersion++;
        }
    }

    #region Renaming the open note

    /// <summary>True while the note's title is a text box.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoteTitleButton))]
    private bool isRenamingNote;

    [ObservableProperty]
    private string noteRenameText = string.Empty;

    /// <summary>Why the new title was refused, shown under the box.</summary>
    [ObservableProperty]
    private string? noteRenameError;

    /// <summary>Turns the note's title into a text box holding the current title.</summary>
    [RelayCommand]
    public void BeginNoteRename()
    {
        if (!CanRenameNote)
            return;

        NoteRenameText = DocumentTitle;
        NoteRenameError = null;
        IsRenamingNote = true;
    }

    [RelayCommand]
    public void CancelNoteRename()
    {
        IsRenamingNote = false;
        NoteRenameError = null;
    }

    /// <summary>Saves the new title. If it is refused, the box stays open with the reason.</summary>
    [RelayCommand]
    public Task CommitNoteRename() => CommitNoteAsync(keepOpenOnError: true);

    /// <summary>Clicking away saves too. If it is refused there is nothing to keep open, so the reason goes in a toast.</summary>
    public Task EndNoteRename() => CommitNoteAsync(keepOpenOnError: false);

    /// <summary>True while a rename is waiting for the save and for plugins, so Enter and losing focus together don't rename twice.</summary>
    private bool _renamingNote;

    private async Task CommitNoteAsync(bool keepOpenOnError)
    {
        // Enter closes the box, which can also end its focus; the second call finds nothing to do.
        if (!IsRenamingNote || _renamingNote || DocumentPath is not { } path)
            return;

        var title = NoteRenameText.Trim();
        if (title == DocumentTitle)
        {
            CancelNoteRename();
            return;
        }

        _renamingNote = true;
        try
        {
            // The title is the note's first line, so what has been typed in the note is saved first. If that fails the reason is already on the page.
            if (!await TrySaveAsync(force: false))
            {
                CancelNoteRename();
                return;
            }

            var oldTitle = DocumentTitle;
            var veto = await plugins.NoteRenamingAsync(new NoteRenamingArgs(Project.Name, Project.Path, path, FullPathFor(path), oldTitle, title));

            // The user may have gone to another note while plugins were asked; the rename belongs to this one.
            if (!string.Equals(DocumentPath, path, StringComparison.OrdinalIgnoreCase))
                return;

            var result = veto is null ? content.RenameNote(Project.Path, path, title) : OperationResult.Refused(veto.Message);
            if (!result.Succeeded)
            {
                if (keepOpenOnError)
                {
                    NoteRenameError = result.Reason;
                }
                else
                {
                    ShowToast(result.Reason ?? "Jot couldn't rename the note.");
                    CancelNoteRename();
                }

                return;
            }

            IsRenamingNote = false;
            NoteRenameError = null;

            // The file has a new first line, and perhaps new links: show it as it is now.
            OpenDocument(path, title);
            UpdateTitleFromFile(path);
            if (!string.IsNullOrEmpty(result.Reason))
                ShowToast(result.Reason, good: true);

            plugins.NoteRenamed(new NoteRenamedArgs(Project.Name, Project.Path, path, FullPathFor(path), oldTitle, title));
        }
        finally
        {
            _renamingNote = false;
        }
    }

    #endregion

    /// <summary>Saves any unsaved edits before leaving the page. If they can't be saved, the user stays to see why.</summary>
    public override Task<bool> CanNavigateAwayAsync() => TrySaveAsync(force: false).AsTask();

    #endregion

    /// <summary>Set when something couldn't be done, such as adding a settings file to a folder.</summary>
    [ObservableProperty]
    private string? pageError;

    [RelayCommand]
    public void DismissPageError() => PageError = null;

    #region Toast

    /// <summary>How long a toast stays up before it goes by itself.</summary>
    private static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(8);

    private DispatcherTimer? _toastTimer;

    /// <summary>A short message that appears over the page and fades away: for something that went wrong in passing.</summary>
    [ObservableProperty]
    private string? toastMessage;

    /// <summary>True when the toast reports something that went well rather than wrong, such as links updated after a rename.</summary>
    [ObservableProperty]
    private bool toastIsGood;

    /// <summary>Shows <paramref name="message"/> as a toast, replacing any already showing.</summary>
    public void ShowToast(string message, bool good = false)
    {
        ToastIsGood = good;
        ToastMessage = message;

        _toastTimer ??= new DispatcherTimer { Interval = ToastDuration };
        _toastTimer.Tick -= OnToastTimerTick;
        _toastTimer.Tick += OnToastTimerTick;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    [RelayCommand]
    public void DismissToast()
    {
        _toastTimer?.Stop();
        ToastMessage = null;
    }

    private void OnToastTimerTick(object? sender, EventArgs e) => DismissToast();

    #endregion

    /// <summary>What is open here, to be put back next time.</summary>
    public TabState CaptureState()
    {
        var folders = new List<string>();
        CollectExpanded(_root, folders);
        return new TabState(Project.FolderName, DocumentPath, folders, IsEditing && HasDocument);
    }

    /// <summary>Opens the folders and file that were open last time. Whatever has gone since is passed over.</summary>
    public void RestoreState(TabState state)
    {
        if (state.Document is { } document && FindNode(document) is { IsFile: true } node)
            SelectedNode = node;

        foreach (var folder in state.Folders ?? [])
        {
            if (FindNode(folder) is { IsFolder: true } open)
                open.IsExpanded = true;
        }

        if (state.Editing && CanEdit)
            IsEditing = true;
    }

    public override Task Initialize()
    {
        if (LooksForNewFolders)
            ScanForNewFolders();

        BuildTree();
        return Task.CompletedTask;
    }

    partial void OnSelectedNodeChanged(FolderNode? value)
    {
        if (_selecting || IsPickingSeveral || value is not { IsPlaceholder: false })
            return;

        var opensAnotherFile = value.IsFile && !value.RelativePath.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase);

        // Moving to another document saves this one first. If that fails, stay on it: the edits and the reason are on screen.
        if (opensAnotherFile)
        {
            var save = TrySaveAsync(force: false);
            if (!save.IsCompleted)
            {
                // Plugins are being asked about the save, which can take a moment. Stay here until they answer, then go on.
                RestoreSelection();
                _ = GoOnWhenSavedAsync(save, value.RelativePath);
                return;
            }

            if (!save.Result)
            {
                RestoreSelection();
                return;
            }
        }

        CurrentPath = FolderOf(value);
        if (value.IsFolder)
            plugins.FolderOpened(FolderArgsFor(value.RelativePath));

        if (opensAnotherFile)
        {
            // A message about something done earlier doesn't belong over the next document.
            PageError = null;
            OpenDocument(value.RelativePath, value.Name);
            AnnounceNoteOpened(value.RelativePath);
        }
    }

    /// <summary>Set by the view while items are being picked out of the list, so that picking one doesn't open it.</summary>
    public bool IsPickingSeveral { get; set; }

    /// <summary>Selects an item that was clicked on and shows it, even if it was already the selected one.</summary>
    public void ShowChosen(FolderNode node)
    {
        if (SelectedNode != node)
            SelectedNode = node;
        else
            OnSelectedNodeChanged(node);
    }

    /// <summary>Puts the selection back on the open document.</summary>
    private void RestoreSelection()
    {
        _selecting = true;
        SelectedNode = DocumentPath is null ? null : FindNode(DocumentPath, expand: false);
        _selecting = false;
    }

    /// <summary>Opens the file that was chosen while a save was waiting for plugins, if the save went through.</summary>
    private async Task GoOnWhenSavedAsync(ValueTask<bool> save, string relativePath)
    {
        if (await save && FindNode(relativePath, expand: false) is { } node)
            SelectedNode = node;
    }

    /// <summary>The folder a node is, or the folder a file is in.</summary>
    private static string FolderOf(FolderNode node) =>
        node.IsFolder ? node.RelativePath : Path.GetDirectoryName(node.RelativePath) ?? string.Empty;

    private void BuildTree()
    {
        var hasChildren = content.List(Project.Path, string.Empty).Entries.Count > 0;
        _root = new FolderNode(content, Project.Path, Project.Name, Path.GetFileName(Project.Path), string.Empty, true, hasChildren, reportError: message => ShowToast(message)) { IsExpanded = true };
        _selecting = true;
        // The page is already the project, so the tree starts at what is inside it. The root node stays as the hidden parent that holds them.
        _root.LoadChildren();
        Tree = _root.Children;
        SelectedNode = null;
        CurrentPath = string.Empty;
        _selecting = false;
    }

    /// <summary>What to call a file that isn't in the loaded part of the tree: its file name, without the ".md" for a note.</summary>
    private static string FileLabel(string path) =>
        path.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);

    /// <summary>Reads a file and shows it on the right. Whatever was open before is let go: save it first.</summary>
    private void OpenDocument(string relativePath, string title)
    {
        IsRenamingNote = false;
        NoteRenameError = null;
        _autosave?.Stop();
        ClearMedia();
        _viewer = FindViewer(relativePath);

        if (_viewer is not null || FileKinds.Of(relativePath) is FileKind.Image or FileKind.Pdf or FileKind.Spreadsheet or FileKind.Html)
        {
            OpenMedia(relativePath, title);
            return;
        }

        var file = content.ReadFile(Project.Path, relativePath);

        _savedText = file.Text ?? string.Empty;

        // Before the note is drawn, so a picture that had been tidied away is there for it.
        PictureCleanup.Restore(Project.Path, _savedText);
        _fileWriteUtc = file.Error is null ? file.LastWriteUtc : SafeLastWriteUtc(Path.Combine(Project.Path, relativePath));
        DocumentPath = relativePath;
        DocumentTitle = title;
        DocumentText = _savedText;
        DocumentError = file.Error;
        IsDirty = false;
        SaveError = null;
        IsConflict = false;
        UpdateDocumentLocation();
        RaiseViewState();
    }

    #region Pictures and PDFs

    /// <summary>What is drawn for an open picture (one bitmap) or PDF (one per page).</summary>
    public ObservableCollection<Avalonia.Media.Imaging.Bitmap> MediaPages { get; } = [];

    /// <summary>True while a PDF is being drawn, which takes a moment for a long one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMediaView))]
    [NotifyPropertyChangedFor(nameof(IsHtmlView))]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isLoadingMedia;

    /// <summary>Set after a copy goes to Downloads, to say so and where.</summary>
    [ObservableProperty]
    private string? downloadNotice;

    /// <summary>Raised on each open, so a render that finishes late can tell it is no longer wanted.</summary>
    private int _mediaVersion;

    /// <summary>A picture or a PDF: shown as it is, never edited.</summary>
    public bool IsMedia => DocumentPath is not null && FileKinds.Of(DocumentPath) is FileKind.Image or FileKind.Pdf;

    /// <summary>The picture or PDF is ready to be drawn.</summary>
    public bool IsMediaView => IsMedia && DocumentError is null && !IsLoadingMedia;

    /// <summary>A workbook, which has Excel to edit it: shown by a viewer plugin if one is in reach, and not shown if none is.</summary>
    public bool IsSpreadsheet => DocumentPath is not null && FileKinds.Of(DocumentPath) == FileKind.Spreadsheet;

    /// <summary>What a workbook shows when no viewer plugin in reach can show it.</summary>
    public const string NoViewerMessage = "Jot has no plugin that can show Excel workbooks here. Open it in Excel to see it.";

    /// <summary>A workbook, and no viewer plugin in reach of it: it says so, and offers Excel.</summary>
    public bool HasNoViewer => IsSpreadsheet && !IsViewerPage && DocumentError is null;

    /// <summary>A web page: shown in a browser view, never edited here.</summary>
    public bool IsHtml => DocumentPath is not null && FileKinds.Of(DocumentPath) == FileKind.Html;

    /// <summary>
    /// The viewer plugin that shows the open file as a web page, or null when the file is shown another way. Looked up
    /// when the file is opened, so what is on screen doesn't change under the user.
    /// </summary>
    private OfferedViewer? _viewer;

    /// <summary>The cache file holding the viewer's page, to delete once something else is shown.</summary>
    private string? _pagePath;

    /// <summary>The open file is shown by a viewer plugin: its page goes in the web view, and the file is never edited here.</summary>
    public bool IsViewerPage => DocumentPath is not null && _viewer is not null;

    /// <summary>The Open button: for a file a viewer shows that isn't a workbook, which has its own Open in Excel.</summary>
    public bool CanOpenInApp => IsViewerPage && !IsSpreadsheet;

    /// <summary>The page is ready to be shown.</summary>
    public bool IsHtmlView => (IsHtml || IsViewerPage) && DocumentError is null && !IsLoadingMedia;

    /// <summary>
    /// The page is on screen. The browser view is a window of its own that sits on top of anything Jot draws over it, so
    /// while a dialog is open the page steps out of the way.
    /// </summary>
    public bool IsHtmlVisible => IsHtmlView && !IsNewItemVisible && !IsReviewVisible && !IsDeleteVisible;

    /// <summary>The full path of the page to show, or null when none is open. The browser view reads the file from here, so the pictures and styles beside it load.</summary>
    [ObservableProperty]
    private string? htmlFilePath;

    /// <summary>Counted up each time a page is opened, so the same page opened again is shown again.</summary>
    [ObservableProperty]
    private int htmlVersion;

    /// <summary>When the open picture, PDF or workbook was last changed, to read it again if something else changes it.</summary>
    private DateTime _mediaWriteUtc;

    private void ClearMedia()
    {
        _mediaVersion++;
        HtmlFilePath = null;
        pluginCatalog.DiscardPage(_pagePath);
        _pagePath = null;
        IsLoadingMedia = false;
        DownloadNotice = null;
        foreach (var page in MediaPages)
            page.Dispose();

        MediaPages.Clear();
    }

    /// <summary>Shows a picture or PDF in place of whatever was open. PDFs are drawn in the background.</summary>
    private void OpenMedia(string relativePath, string title)
    {
        _savedText = string.Empty;
        _fileWriteUtc = default;
        DocumentPath = relativePath;
        DocumentTitle = title;
        DocumentText = string.Empty;
        IsDirty = false;
        SaveError = null;
        IsConflict = false;
        DocumentError = null;
        UpdateDocumentLocation();

        var fullPath = Path.Combine(Project.Path, relativePath);
        _mediaWriteUtc = File.GetLastWriteTimeUtc(fullPath);

        // A page is read by the browser view itself, from where it is, so it isn't loaded here.
        if (FileKinds.Of(relativePath) == FileKind.Html)
        {
            if (!File.Exists(fullPath))
                DocumentError = "This file no longer exists. Refresh to see what is there now.";

            RaiseViewState();
            if (DocumentError is null)
            {
                HtmlFilePath = fullPath;
                HtmlVersion++;
            }

            return;
        }

        // A workbook is shown by a viewer plugin. With none in reach there is nothing to read it for: the page says so.
        if (_viewer is null && FileKinds.Of(relativePath) == FileKind.Spreadsheet)
        {
            if (!File.Exists(fullPath))
                DocumentError = "This file no longer exists. Refresh to see what is there now.";

            RaiseViewState();
            return;
        }

        var bytes = content.ReadBytes(Project.Path, relativePath);
        if (bytes.Data is null)
        {
            DocumentError = bytes.Error;
            RaiseViewState();
            return;
        }

        IsLoadingMedia = true;
        RaiseViewState();
        _ = _viewer is { } viewer
            ? ShowWithViewerAsync(viewer, relativePath, bytes.Data, _mediaVersion)
            : DrawMediaAsync(relativePath, bytes.Data, _mediaVersion);
    }

    /// <summary>The viewer plugin in reach of the file, if one claims its extension.</summary>
    private OfferedViewer? FindViewer(string relativePath)
    {
        var extension = Path.GetExtension(relativePath);
        return extension.Length == 0
            ? null
            : pluginCatalog.ViewerFor(Path.Combine(Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty), extension);
    }

    /// <summary>Has the plugin make a page for the file, in the background, and shows it in the web view.</summary>
    private async Task ShowWithViewerAsync(OfferedViewer viewer, string relativePath, byte[] data, int version)
    {
        string? savedPage = null;
        try
        {
            var args = new ViewFileArgs(Path.GetExtension(relativePath).ToLowerInvariant(), Path.GetFileName(relativePath), data,
                Project.Name, Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty);
            var page = await pluginCatalog.ViewAsync(viewer, args);

            if (version == _mediaVersion && !page.Succeeded)
            {
                DocumentError = page.Error;
                return;
            }

            if (version != _mediaVersion)
                return;

            savedPage = await pluginCatalog.SavePageAsync(page.Html!);

            // The user moved on while the page was made or saved.
            if (version != _mediaVersion)
            {
                pluginCatalog.DiscardPage(savedPage);
                return;
            }

            if (savedPage is null)
            {
                DocumentError = $"Jot couldn't prepare the page that {viewer.PluginName} made for this file.";
                return;
            }

            _pagePath = savedPage;
            HtmlFilePath = savedPage;
            HtmlVersion++;
        }
        finally
        {
            if (version == _mediaVersion)
            {
                IsLoadingMedia = false;
                RaiseViewState();
            }
        }
    }

    private async Task DrawMediaAsync(string relativePath, byte[] data, int version)
    {
        try
        {
            var pages = await DocumentPreview.RenderAsync(FileKinds.Of(relativePath), data);

            // The user moved on while this was drawing.
            if (version != _mediaVersion)
            {
                foreach (var page in pages)
                    page.Dispose();

                return;
            }

            foreach (var page in pages)
                MediaPages.Add(page);

            if (pages.Count == 0)
                DocumentError = "Jot couldn't show this file.";
        }
        catch (Exception)
        {
            // A damaged or password-protected file; the drawing libraries throw all sorts.
            if (version == _mediaVersion)
                DocumentError = FileKinds.Of(relativePath) == FileKind.Pdf
                    ? $"Jot couldn't open this PDF. It may be damaged or protected by a password."
                    : $"Jot couldn't open this picture. It may be damaged.";
        }
        finally
        {
            if (version == _mediaVersion)
            {
                IsLoadingMedia = false;
                RaiseViewState();
            }
        }
    }

    /// <summary>
    /// Opens the workbook in Excel for editing. Without Excel it goes to whatever the system opens .xlsx files with.
    /// Jot notices when the file has changed and shows the new version when the user comes back.
    /// </summary>
    [RelayCommand]
    public void OpenInExcel()
    {
        if (DocumentPath is not { } path || !IsSpreadsheet)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            if (!TryStartExcel(full))
                Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });

            DownloadNotice = "Opened for editing. Changes show here when you come back.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the workbook: {ex.Message}");
        }
    }

    /// <summary>Opens a file that a viewer plugin shows in the program the system uses for it, to edit it there. Jot shows the new version when the user comes back.</summary>
    [RelayCommand]
    public void OpenInApp()
    {
        if (DocumentPath is not { } path || !IsViewerPage)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            DownloadNotice = "Opened. Changes show here when you come back.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the file: {ex.Message}");
        }
    }

    /// <summary>Opens the page in the system's browser, to use it as a page: with its scripts, and links that can be followed.</summary>
    [RelayCommand]
    public void OpenInBrowser()
    {
        if (DocumentPath is not { } path || !IsHtml)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            DownloadNotice = "Opened in your browser.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the page: {ex.Message}");
        }
    }

    /// <summary>Opens a folder from the list in the system's file manager: File Explorer, or Finder on a Mac.</summary>
    public void OpenFolder(FolderNode node)
    {
        // The separator on the end says it is the folder that is meant. Without it Windows may run a program of the
        // same name sitting beside it.
        var full = Path.TrimEndingDirectorySeparator(FullPathOf(node)) + Path.DirectorySeparatorChar;
        if (!Directory.Exists(full))
        {
            ShowToast("This folder no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the folder: {ex.Message}");
        }
    }

    /// <summary>Starts Excel itself, if it is installed, so it is Excel that opens the file and not some other program. False if it isn't.</summary>
    private static bool TryStartExcel(string file)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("excel.exe", $"\"{file}\"") { UseShellExecute = true });
                return true;
            }

            if (OperatingSystem.IsMacOS())
            {
                var start = new ProcessStartInfo("open") { UseShellExecute = false };
                start.ArgumentList.Add("-a");
                start.ArgumentList.Add("Microsoft Excel");
                start.ArgumentList.Add(file);
                using var process = Process.Start(start);
                process?.WaitForExit(3000);
                return process is { ExitCode: 0 };
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // Not installed: the caller falls back to the default program.
        }

        return false;
    }

    /// <summary>
    /// Reads the open document again if something else has changed the file: a workbook saved in Excel, or a note synced
    /// from another computer. Called when the window is brought back to the front. Unsaved edits are never thrown away:
    /// saving them reports the clash instead.
    /// </summary>
    public void ReloadIfChangedOnDisk()
    {
        if (DocumentPath is not { } path || IsLoadingMedia || IsDirty)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full) || !HasChangedOnDisk(full))
            return;

        OpenDocument(path, DocumentTitle);

        // A note is listed by its first heading, which the change may have altered.
        if (IsMarkdownDocument)
            UpdateTitleFromFile(path);
    }

    private static DateTime SafeLastWriteUtc(string fullPath)
    {
        try
        {
            return File.GetLastWriteTimeUtc(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    /// <summary>True when the open document's file has been changed since Jot read or last saved it.</summary>
    private bool HasChangedOnDisk(string fullPath)
    {
        var known = IsMedia || IsSpreadsheet || IsHtml || IsViewerPage ? _mediaWriteUtc : _fileWriteUtc;
        try
        {
            return File.GetLastWriteTimeUtc(fullPath) != known;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Copies the open picture, PDF or workbook into a folder, such as Downloads, and says where it went.</summary>
    public void SaveCopyTo(string folder, string folderName)
    {
        if (DocumentPath is not { } path || !CanDownload)
            return;

        var result = content.CopyOut(Project.Path, path, folder);
        if (!result.Succeeded)
        {
            DownloadNotice = null;
            ShowToast(result.Reason ?? "Jot couldn't save a copy.");
            return;
        }

        DownloadNotice = $"Saved to {folderName} as {Path.GetFileName(result.SavedPath)}";
    }

    #endregion

    /// <summary>Words the path to the open document with the names the user gave the folders, which the tree knows.</summary>
    private void UpdateDocumentLocation()
    {
        if (DocumentPath is null)
        {
            DocumentLocation = string.Empty;
            return;
        }

        var steps = new List<string> { Project.Name };
        var path = string.Empty;
        foreach (var segment in (Path.GetDirectoryName(DocumentPath) ?? string.Empty).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? segment : Path.Combine(path, segment);
            steps.Add(FindNode(path, expand: false)?.Name ?? segment);
        }

        DocumentLocation = string.Join("  ›  ", steps);
    }

    /// <summary>Reads everything again, for changes made outside Jot, and stays where it was if that is still there.</summary>
    [RelayCommand]
    public async Task Refresh()
    {
        if (!await TrySaveAsync(force: false))
            return;

        // An explicit refresh asks again about folders the user said "Not now" to.
        _skipped.Clear();
        _reviewDone = 0;
        ScanForNewFolders();
        RebuildTree();
    }

    /// <summary>
    /// Reads the tree again because something outside the user's own actions, a plugin, made or changed files. Unlike
    /// <see cref="Refresh"/> it doesn't save first (that would be a save the user didn't ask for), and it never throws
    /// away unsaved edits: if the open note has any, it stays as it is and the usual clash check deals with its file
    /// when the user saves. It doesn't look for folders without a settings file, which can open a question to answer.
    /// Call on the UI thread.
    /// </summary>
    public void RefreshAfterOutsideChange() => RebuildTree(keepEdits: true);

    /// <summary>Reads the tree again, keeping the same folders open, the same item selected and the same document open where they still exist.</summary>
    /// <param name="remap">Gives the new path of something that has been moved, so what was open or selected under its old path is found again.</param>
    /// <param name="alsoExpand">A folder to open as well, such as the one something was just moved into.</param>
    /// <param name="keepEdits">Leave the open document alone while it has unsaved edits, even if its file has changed or gone.</param>
    private void RebuildTree(Func<string, string>? remap = null, string? alsoExpand = null, bool keepEdits = false)
    {
        remap ??= static path => path;
        var selectedPath = SelectedNode is { IsPlaceholder: false } selected ? remap(selected.RelativePath) : string.Empty;
        var expanded = new List<string>();
        CollectExpanded(_root, expanded);
        expanded = expanded.Select(remap).ToList();
        if (!string.IsNullOrEmpty(alsoExpand))
        {
            // Every folder on the way down must be open for the moved item to show.
            var path = string.Empty;
            foreach (var segment in alsoExpand.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                path = path.Length == 0 ? segment : Path.Combine(path, segment);
                expanded.Add(path);
            }
        }

        BuildTree();
        foreach (var folder in expanded)
        {
            if (FindNode(folder) is { } node)
                node.IsExpanded = true;
        }

        if (selectedPath.Length > 0 && FindNode(selectedPath) is { } found)
        {
            _selecting = true;
            SelectedNode = found;
            CurrentPath = FolderOf(found);
            _selecting = false;
        }

        if (DocumentPath is null)
            return;

        var full = Path.Combine(Project.Path, DocumentPath);
        if (!File.Exists(full))
        {
            if (!(keepEdits && IsDirty))
                CloseDocument();

            return;
        }

        // Read the document again only if it changed meanwhile, or is a page whose place on disk changed (the browser view
        // reads it from there). Otherwise what is on screen stays as it is: the same sheet, the same pages, the same place.
        var name = FindNode(DocumentPath, expand: false)?.Name ?? FileLabel(DocumentPath);
        if (!(keepEdits && IsDirty)
            && (HasChangedOnDisk(full) || (IsHtml && !string.Equals(HtmlFilePath, full, StringComparison.OrdinalIgnoreCase))))
        {
            OpenDocument(DocumentPath, name);
            return;
        }

        DocumentTitle = name;
        UpdateDocumentLocation();
        RaiseViewState();
    }

    private void CloseDocument()
    {
        IsRenamingNote = false;
        NoteRenameError = null;
        AnnounceNoteClosed();
        _autosave?.Stop();
        ClearMedia();
        _savedText = string.Empty;
        DocumentPath = null;
        DocumentTitle = string.Empty;
        DocumentLocation = string.Empty;
        DocumentText = string.Empty;
        DocumentError = null;
        IsDirty = false;
        SaveError = null;
        IsConflict = false;
        IsEditing = false;
        RaiseViewState();
    }


    #region Changes made by other programs

    /// <summary>Counted up when Jot changes the tree without reading it afresh.</summary>
    private int _treeVersion;

    private bool _checking;

    /// <summary>Set by the view: true while the list is being dragged on or has its menu open, when it mustn't move.</summary>
    public Func<bool> IsListInUse { get; set; } = static () => false;

    /// <summary>True while the user is in the middle of something that the list shouldn't change under.</summary>
    private bool IsBusy => IsRenaming || IsRenamingNote || IsNewItemVisible || IsReviewVisible || IsDeleteVisible || IsListInUse();

    /// <summary>
    /// Brings the list up to date with what other programs have added, removed or renamed. Only the list changes: what is
    /// open, selected and scrolled to stays, and so does the document on the right. Unlike <see cref="Refresh"/> it writes
    /// nothing and asks nothing: folders made outside Jot are listed by their own names until the project is next opened
    /// or refreshed. The disk is read in the background. Call on the UI thread.
    /// </summary>
    public async Task CheckForOutsideChangesAsync()
    {
        if (_checking || _root is null || IsBusy)
            return;

        _checking = true;
        try
        {
            var root = _root;
            var version = _treeVersion;
            var projectPath = Project.Path;

            // Only the folders that have been read: the others are read when they are opened.
            var folders = new List<(FolderNode Node, string? Stamp)>();
            CollectLoaded(root, folders);

            var changed = await Task.Run(() =>
            {
                var found = new List<(FolderNode Node, string Stamp, IReadOnlyList<ProjectEntry> Entries)>();
                foreach (var (node, known) in folders)
                {
                    // A folder that has gone, or can't be read, is left to the listing of the folder it is in.
                    if (content.Stamp(projectPath, node.RelativePath) is not { } stamp || stamp == known)
                        continue;

                    var listing = content.List(projectPath, node.RelativePath);
                    if (listing.Error is null)
                        found.Add((node, stamp, listing.Entries));
                }

                return found;
            });

            // If the tree has been read again or added to meanwhile, or the user has started something, look again later.
            if (changed.Count > 0 && root == _root && version == _treeVersion && !IsBusy)
                ApplyOutsideChanges(changed);
        }
        finally
        {
            _checking = false;
        }
    }

    private void ApplyOutsideChanges(List<(FolderNode Node, string Stamp, IReadOnlyList<ProjectEntry> Entries)> changed)
    {
        var selected = SelectedNode;

        // The selected item and the folders it is in stay put, and the rest are reordered round them.
        var still = new HashSet<FolderNode>();
        if (selected is not null)
        {
            var path = string.Empty;
            foreach (var segment in selected.RelativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                path = path.Length == 0 ? segment : Path.Combine(path, segment);
                if (FindNode(path, expand: false) is { } step)
                    still.Add(step);
            }
        }

        _selecting = true;
        try
        {
            foreach (var (node, stamp, entries) in changed)
            {
                node.Merge(entries, still.Contains);
                node.Stamp = stamp;
            }

            if (selected is not null)
                SelectedNode = FindNode(selected.RelativePath, expand: false) == selected ? selected : null;

            // New things are made in the selected folder, which may have gone.
            while (CurrentPath.Length > 0 && FindNode(CurrentPath, expand: false) is null)
                CurrentPath = Path.GetDirectoryName(CurrentPath) ?? string.Empty;
        }
        finally
        {
            _selecting = false;
        }

        UpdateDocumentLocation();
        OnPropertyChanged(nameof(IsDocumentStarred));
    }

    private static void CollectLoaded(FolderNode folder, List<(FolderNode, string?)> found)
    {
        found.Add((folder, folder.Stamp));
        foreach (var child in folder.Children.Where(x => x.IsFolder && x.IsLoaded))
            CollectLoaded(child, found);
    }

    #endregion

    #region Folders made outside Jot

    /// <summary>Folders found without a settings file and with a name that breaks the rules, waiting for the user to decide.</summary>
    private readonly Queue<ProjectEntry> _reviewQueue = new();

    /// <summary>Folders the user chose "Not now" for. Left alone until the project is opened again or refreshed.</summary>
    private readonly HashSet<string> _skipped = new(StringComparer.OrdinalIgnoreCase);

    private ProjectEntry? _reviewing;
    private int _reviewDone;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isReviewVisible;

    /// <summary>The folder's current name.</summary>
    [ObservableProperty]
    private string reviewFolderName = string.Empty;

    /// <summary>Where the folder is, such as "in kitchen".</summary>
    [ObservableProperty]
    private string reviewLocation = string.Empty;

    /// <summary>The suggested new name, which the user can change.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReviewFolderPreview))]
    [NotifyCanExecuteChangedFor(nameof(RenameReviewedCommand))]
    private string reviewNewName = string.Empty;

    [ObservableProperty]
    private string? reviewError;

    /// <summary>"1 of 3", shown only when there is more than one folder to review.</summary>
    [ObservableProperty]
    private string reviewProgress = string.Empty;

    public string ReviewFolderPreview => DescribeFolder(ReviewNewName);

    /// <summary>
    /// Looks through the whole project for folders made outside Jot. One that already follows the naming rules just
    /// gets its settings file; one that doesn't is queued so the user can decide about a rename.
    /// </summary>
    private void ScanForNewFolders()
    {
        var failures = new List<string>();
        _reviewQueue.Clear();

        foreach (var folder in content.FindUnregisteredFolders(Project.Path))
        {
            if (!ProjectNaming.IsStandard(folder.Name))
            {
                if (!_skipped.Contains(folder.RelativePath))
                    _reviewQueue.Enqueue(folder);

                continue;
            }

            var result = content.AdoptFolder(Project.Path, folder.RelativePath, null);
            if (!result.Succeeded)
                failures.Add(result.Reason ?? folder.Name);
        }

        PageError = failures.Count == 0 ? null : string.Join(" ", failures);
        ShowNextReview();
    }

    private void ShowNextReview()
    {
        if (!_reviewQueue.TryDequeue(out var next))
        {
            _reviewing = null;
            _reviewDone = 0;
            IsReviewVisible = false;
            return;
        }

        _reviewing = next;
        ReviewFolderName = next.Name;
        ReviewLocation = Path.GetDirectoryName(next.RelativePath) is { Length: > 0 } parent ? $"in {parent}" : $"in {Project.Name}";
        ReviewNewName = ProjectNaming.Normalize(next.Name);
        ReviewError = null;

        var total = _reviewDone + 1 + _reviewQueue.Count;
        ReviewProgress = total > 1 ? $"{_reviewDone + 1} of {total}" : string.Empty;
        IsReviewVisible = true;
    }

    /// <summary>Renames the folder as suggested (or as edited), and gives it its settings file.</summary>
    [RelayCommand(CanExecute = nameof(CanRenameReviewed))]
    public Task RenameReviewed() => FinishReview(ReviewNewName);

    /// <summary>Gives the folder its settings file and leaves its name alone.</summary>
    [RelayCommand]
    public Task KeepReviewedName() => FinishReview(null);

    /// <summary>Decides nothing: the folder is offered again when the project is next opened or refreshed.</summary>
    [RelayCommand]
    public void SkipReviewed()
    {
        if (_reviewing is not null)
            _skipped.Add(_reviewing.RelativePath);

        _reviewDone++;
        ShowNextReview();
    }

    private bool CanRenameReviewed() => ProjectNaming.GetFolderProblem(ProjectNaming.Normalize(ReviewNewName)) is null;

    private async Task FinishReview(string? newFolderName)
    {
        if (_reviewing is null)
            return;

        // A rename can move the open document, so put any edits to it safely on disk first.
        if (!await TrySaveAsync(force: false))
        {
            ReviewError = SaveError;
            return;
        }

        var result = content.AdoptFolder(Project.Path, _reviewing.RelativePath, newFolderName);
        if (!result.Succeeded)
        {
            ReviewError = result.Reason;
            return;
        }

        // A rename changes the path of everything inside the folder, so look again rather than trust the queue.
        _reviewDone++;
        ScanForNewFolders();
        RebuildTree();
    }

    private static string DescribeFolder(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "The folder name will appear here";

        var normalized = ProjectNaming.Normalize(name);
        return ProjectNaming.GetFolderProblem(normalized) ?? normalized;
    }

    #endregion

    private static void CollectExpanded(FolderNode node, List<string> found)
    {
        foreach (var child in node.Children.Where(x => x.IsFolder && x.IsExpanded && !x.IsPlaceholder))
        {
            found.Add(child.RelativePath);
            CollectExpanded(child, found);
        }
    }

    #region Moving

    /// <summary>
    /// Moves folders and files into the folder <paramref name="target"/> is (or, for a file, the folder it is in). A null
    /// target is the project itself. Whatever is there already is left alone. What can't be moved is named with the
    /// reason; the rest still go.
    /// </summary>
    /// <returns>What was moved, as it now is in the list.</returns>
    public async Task<IReadOnlyList<FolderNode>> MoveNodesAsync(IReadOnlyList<FolderNode> sources, FolderNode? target)
    {
        var targetFolder = target is null ? string.Empty : FolderOf(target);
        var separator = Path.DirectorySeparatorChar;
        bool Inside(string path, string folder) =>
            path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + separator, StringComparison.OrdinalIgnoreCase);

        var moving = sources
            .Where(x => !x.IsPlaceholder && !string.Equals(Path.GetDirectoryName(x.RelativePath) ?? string.Empty, targetFolder, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (moving.Count == 0)
            return [];

        // What is open is written first: to its old place if it is being moved, so the edits come along, and because the tree is read again afterwards.
        if (!await TrySaveAsync(force: false))
            return [];

        var moves = new List<(string OldPath, string NewPath)>();
        var problems = new List<string>();
        foreach (var source in moving)
        {
            if (source.IsFolder && Inside(targetFolder, source.RelativePath))
            {
                problems.Add("A folder can't be moved into itself.");
                continue;
            }

            var veto = await plugins.NoteMovingAsync(new NoteMovingArgs(Project.Name, Project.Path, source.RelativePath, FullPathFor(source.RelativePath), targetFolder));
            var result = veto is null ? content.Move(Project.Path, source.RelativePath, targetFolder) : OperationResult.Refused(veto.Message);
            if (result.Succeeded)
                moves.Add((source.RelativePath, Path.Combine(targetFolder, source.FolderName)));
            else
                problems.Add(result.Reason ?? $"Jot couldn't move \"{source.Name}\".");
        }

        if (problems.Count > 0)
            ShowToast(string.Join(" ", problems));

        if (moves.Count == 0)
            return [];

        PageError = null;
        string Remap(string path)
        {
            foreach (var (oldPath, newPath) in moves)
            {
                if (Inside(path, oldPath))
                    return newPath + path[oldPath.Length..];
            }

            return path;
        }

        if (DocumentPath is { } document)
            DocumentPath = Remap(document);

        if (_announcedNote is { } announced)
            _announcedNote = Remap(announced);

        foreach (var (oldPath, newPath) in moves)
            plugins.NoteMoved(new NoteMovedArgs(Project.Name, Project.Path, newPath, FullPathFor(newPath), oldPath));

        // Show them where they are now, and keep the same note open.
        RebuildTree(Remap, targetFolder);
        var moved = moves.Select(x => FindNode(x.NewPath)).OfType<FolderNode>().ToList();

        // The open document stays the selected one if it was among them.
        if ((moved.FirstOrDefault(x => x.RelativePath.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase)) ?? moved.FirstOrDefault()) is { } first)
        {
            _selecting = true;
            SelectedNode = first;
            CurrentPath = FolderOf(first);
            _selecting = false;
        }

        return moved;
    }

    /// <summary>
    /// Adds files dropped from outside Jot to the folder <paramref name="target"/> is (or, for a file, the folder it is in);
    /// a null target is the project itself. Files that can't be added are named with the reason; the rest still go in.
    /// </summary>
    public async Task ImportFilesAsync(IReadOnlyList<string> paths, FolderNode? target)
    {
        if (paths.Count == 0)
            return;

        // What is open is written first, because the tree is read again afterwards.
        if (!await TrySaveAsync(force: false))
            return;

        var targetFolder = target is null ? string.Empty : FolderOf(target);
        var added = new List<string>();
        var problems = new List<string>();

        // A note's pictures folder dragged in with the note comes along with it anyway, so it isn't refused as a folder.
        var notes = paths.Where(x => x.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase))
            .Select(x => Path.Combine(Path.GetDirectoryName(x) ?? string.Empty, Path.GetFileNameWithoutExtension(x) + ProjectContentService.AssetsFolderSuffix))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Where(x => !notes.Contains(Path.TrimEndingDirectorySeparator(x))))
        {
            // Plugins are only asked about files Jot would take. The rest go on to be refused with the usual reason.
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            var veto = !Directory.Exists(path) && ProjectContentService.IsImportable(name)
                ? await plugins.NoteCreatingAsync(new NoteCreatingArgs(Project.Name, Project.Path, targetFolder, name, NoteSource.Imported))
                : null;
            if (veto is not null)
            {
                problems.Add(veto.Message);
                continue;
            }

            var result = content.Import(Project.Path, targetFolder, path);
            if (result.Succeeded && result.SavedPath is not null)
            {
                var relative = Path.GetRelativePath(Project.Path, result.SavedPath);
                added.Add(relative);
                plugins.NoteCreated(NoteArgsFor(relative));
            }
            else if (result.Reason is not null)
            {
                problems.Add(result.Reason);
            }
        }

        PageError = null;
        if (problems.Count > 0)
            ShowToast(string.Join(" ", problems));

        if (added.Count == 0)
            return;

        RebuildTree(alsoExpand: targetFolder);

        // A single file is opened so it can be seen at once; several are just shown in the list.
        if (added.Count == 1 && FindNode(added[0]) is { } node)
            SelectedNode = node;
    }

    #endregion

    #region Deleting

    /// <summary>What the confirmation is about, relative to the project folder. Empty when nothing is being asked.</summary>
    private IReadOnlyList<string> _deletePaths = [];

    /// <summary>True while the user is being asked whether to delete something.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isDeleteVisible;

    /// <summary>"Delete this note?", "Delete this file?", "Delete this folder?" or "Delete these 3 items?".</summary>
    [ObservableProperty]
    private string deleteTitle = string.Empty;

    /// <summary>What the list calls what is to be deleted, one to a line.</summary>
    [ObservableProperty]
    private string deleteName = string.Empty;

    /// <summary>Where it is on disk, from the project folder. Empty for several, whose lines say where each is.</summary>
    [ObservableProperty]
    private string deleteLocation = string.Empty;

    /// <summary>What goes with it.</summary>
    [ObservableProperty]
    private string deleteContents = string.Empty;

    /// <summary>Whether it can be got back.</summary>
    [ObservableProperty]
    private string deleteFate = string.Empty;

    [ObservableProperty]
    private string deleteButtonText = string.Empty;

    private bool _deleteToRecycleBin;

    /// <summary>How many of several items the question names before it just counts the rest.</summary>
    private const int DeleteNamesShown = 8;

    /// <summary>
    /// Asks the user whether to delete files and folders of the list. Nothing is touched until they say so. If any one of
    /// them can't be deleted, its reason is given and nothing is asked.
    /// </summary>
    public void AskToDelete(IReadOnlyList<FolderNode> nodes)
    {
        var doomed = new List<(FolderNode Node, DeletePreview Preview)>();
        foreach (var node in nodes.Where(x => !x.IsPlaceholder))
        {
            // A running plugin's files are locked, so the folder would only be half deleted.
            if (node.IsFolder && PluginInUseWithin(node.RelativePath) is { } plugin)
            {
                ShowToast($"{(nodes.Count == 1 ? "This folder" : $"\"{node.Name}\"")} holds the plugin \"{plugin.Name}\", which Jot is using. Remove it in Administration first.");
                return;
            }

            var preview = content.PreviewDelete(Project.Path, node.RelativePath);
            if (preview.Problem is not null)
            {
                ShowToast(preview.Problem);
                return;
            }

            doomed.Add((node, preview));
        }

        if (doomed.Count == 0)
            return;

        _deletePaths = doomed.Select(x => x.Node.RelativePath).ToList();
        _deleteToRecycleBin = doomed.All(x => x.Preview.ToRecycleBin);
        if (doomed is [var (only, about)])
            DescribeDeletingOne(only, about);
        else
            DescribeDeletingSeveral(doomed);

        IsDeleteVisible = true;
    }

    private void DescribeDeletingOne(FolderNode node, DeletePreview preview)
    {
        var kind = KindOf(node, preview);
        DeleteTitle = $"Delete this {kind}?";
        DeleteName = node.Name;
        DeleteLocation = node.RelativePath.Replace('\\', '/');
        DeleteContents = DescribeContents(preview);
        DeleteFate = preview.ToRecycleBin
            ? "It goes to the Recycle Bin, so you can get it back from there."
            : "It is deleted for good. This can't be undone.";
        DeleteButtonText = $"Delete {kind}";
    }

    private void DescribeDeletingSeveral(IReadOnlyList<(FolderNode Node, DeletePreview Preview)> doomed)
    {
        // "3 notes" when they are all one kind, "3 items" when they aren't.
        var kinds = doomed.Select(x => KindOf(x.Node, x.Preview)).Distinct().ToList();
        var what = $"{doomed.Count} {(kinds.Count == 1 ? kinds[0] : "item")}s";

        var lines = doomed.Take(DeleteNamesShown)
            .Select(x => Path.GetDirectoryName(x.Node.RelativePath) is { Length: > 0 } folder ? $"{x.Node.Name}  (in {folder.Replace('\\', '/')})" : x.Node.Name)
            .ToList();
        if (doomed.Count > DeleteNamesShown)
            lines.Add($"and {doomed.Count - DeleteNamesShown} more");

        var previews = doomed.Select(x => x.Preview).ToList();
        var forGood = previews.Count(x => !x.ToRecycleBin);

        DeleteTitle = $"Delete these {what}?";
        DeleteName = string.Join(Environment.NewLine, lines);
        DeleteLocation = string.Empty;
        DeleteContents = DescribeContents(previews);
        DeleteFate = forGood == 0 ? "They go to the Recycle Bin, so you can get them back from there."
            : forGood == previews.Count ? "They are deleted for good. This can't be undone."
            : $"{forGood} of them can't go to the Recycle Bin and will be deleted for good.";
        DeleteButtonText = $"Delete {what}";
    }

    private static string KindOf(FolderNode node, DeletePreview preview) =>
        preview.IsFolder ? "folder"
        : node.RelativePath.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase) ? "note"
        : "file";

    /// <summary>What goes with several things: what is in the folders among them, and the pictures of the notes.</summary>
    private static string DescribeContents(IReadOnlyList<DeletePreview> previews)
    {
        var folders = previews.Where(x => x.IsFolder).ToList();
        var inFolders = new DeletePreview(null, true, folders.Sum(x => x.Files), folders.Sum(x => x.Folders), Pictures: folders.Sum(x => x.Pictures));
        var withPictures = previews.Where(x => !x.IsFolder && x.AssetsFolder is not null).ToList();
        var pictures = withPictures.Sum(x => x.Pictures);

        var sentences = new List<string>();
        if (inFolders.Files + inFolders.Folders + inFolders.Pictures > 0)
            sentences.Add(DescribeContents(inFolders, folders.Count == 1 ? "in the folder" : "in the folders"));
        if (withPictures is [var one])
            sentences.Add($"The pictures folder {one.AssetsFolder} is deleted with its note.");
        else if (withPictures.Count > 1)
            sentences.Add($"The notes' pictures folders ({pictures} {(pictures == 1 ? "file" : "files")} in all) are deleted with them.");

        return string.Join(" ", sentences);
    }

    private static string DescribeContents(DeletePreview preview, string inside = "in it")
    {
        static string Count(int number, string what) => $"{number} {what}{(number == 1 ? "" : "s")}";

        if (!preview.IsFolder)
        {
            return preview.AssetsFolder is null
                ? string.Empty
                : $"Its pictures folder, {preview.AssetsFolder} ({Count(preview.Pictures, "file")}), is deleted with it.";
        }

        var parts = new List<string>();
        if (preview.Files > 0)
            parts.Add(Count(preview.Files, "file"));
        if (preview.Folders > 0)
            parts.Add(Count(preview.Folders, "folder"));
        if (preview.Pictures > 0)
            parts.Add($"{Count(preview.Pictures, "picture")} belonging to notes");

        var list = parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}",
        };

        return list is null ? "There are no files in it." : $"Everything {inside} is deleted too: {list}.";
    }

    [RelayCommand]
    public void CancelDelete()
    {
        IsDeleteVisible = false;
        _deletePaths = [];
    }

    /// <summary>The user said yes. The tabs do the deleting, since another tab on this project may have a file open.</summary>
    [RelayCommand]
    public Task ConfirmDelete()
    {
        var paths = _deletePaths;
        if (paths.Count == 0)
            return Task.CompletedTask;

        CancelDelete();
        return MainWindow.SendMessage(this, AppMessageConstants.DELETE_ITEMS, paths);
    }

    /// <summary>
    /// Gets ready for files and folders to be deleted or renamed. If the open document is among them, what was typed is
    /// saved and nothing more is saved until <see cref="ReleaseSaving"/>, so nothing is written to a path that is going.
    /// </summary>
    /// <returns>True if saving is now held, which <see cref="FinishDelete"/> or <see cref="FinishFolderRename"/> must be told.</returns>
    public async Task<bool> HoldSavingAsync(IReadOnlyList<string> relativePaths)
    {
        if (DocumentPath is not { } open || !relativePaths.Any(x => IsWithin(open, x)))
            return false;

        // If it can't be saved the change goes ahead: a delete wasn't wanted anyway, and a rename keeps what was typed.
        await TrySaveAsync(force: false);
        _autosave?.Stop();
        await _saveLock.WaitAsync();
        return true;
    }

    private void ReleaseSaving()
    {
        _saveLock.Release();
        if (IsDirty && IsEditing)
            RestartAutosave();
    }

    /// <summary>Deletes, and says how it went. Every page on the project must have been held first.</summary>
    public void Delete(IReadOnlyList<string> relativePaths)
    {
        var problems = new List<string>();
        var deleted = new List<string>();
        foreach (var path in relativePaths)
        {
            var result = content.Delete(Project.Path, path);
            if (result.Succeeded)
                deleted.Add(path);

            // A delete that worked can still have something to say.
            if (!result.Succeeded || result.Reason is not null)
                problems.Add(result.Reason ?? $"Jot couldn't delete \"{Path.GetFileName(path)}\".");
        }

        if (problems.Count > 0)
        {
            ShowToast(string.Join(" ", problems));
        }
        else
        {
            var what = deleted.Count == 1 ? $"\"{Path.GetFileName(deleted[0])}\"" : $"{deleted.Count} items";
            ShowToast(_deleteToRecycleBin ? $"Moved {what} to the Recycle Bin." : $"Deleted {what}.", good: true);
        }

        if (deleted.Count > 0)
            PageError = null;
    }

    /// <summary>
    /// After a delete, whether or not it worked: closes the open document if its file has gone, lets saving carry on
    /// otherwise, and reads the list again.
    /// </summary>
    public void FinishDelete(IReadOnlyList<string> relativePaths, bool held)
    {
        // Closed before saving is let go, so nothing still waiting to save writes the file back.
        if (DocumentPath is { } open && relativePaths.Any(x => IsWithin(open, x)) && !File.Exists(FullPathFor(open)))
            CloseDocument();

        if (held)
            ReleaseSaving();

        RebuildTree(keepEdits: true);
    }

    /// <summary>A plugin Jot is using whose files are in this folder of the project, or null when there is none.</summary>
    private PluginInfo? PluginInUseWithin(string relativePath) =>
        pluginCatalog.Plugins.FirstOrDefault(x => x.Status is PluginStatus.Loaded or PluginStatus.Failed
            && IsWithin(x.FolderPath, FullPathFor(relativePath)));

    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or is inside it.</summary>
    private static bool IsWithin(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    #endregion

    #region New folder, note or file, and renaming a folder

    /// <summary>What the open dialog is making.</summary>
    private enum NewItemKind { Folder, Note, File, RenameFolder }

    private NewItemKind _newItemKind;

    /// <summary>The kind of file the dialog is making, when it is making one a plugin offers.</summary>
    private OfferedFileType? _newFileType;

    /// <summary>
    /// What the new-file menu offers in the open folder: a note, then each kind of file plugins offer here. Empty when
    /// no plugin offers any, and then the button just makes a note. It depends on the folder, so it is asked each time.
    /// </summary>
    public IReadOnlyList<NewFileChoice> NewFileChoices()
    {
        var offered = pluginCatalog.FileTypesFor(FullPathFor(CurrentPath));
        if (offered.Count == 0)
            return [];

        var choices = new List<NewFileChoice> { new("Note", null) };
        foreach (var type in offered)
        {
            var shared = offered.Count(x => string.Equals(x.Type.Name, type.Type.Name, StringComparison.OrdinalIgnoreCase)) > 1;
            choices.Add(new NewFileChoice(shared ? $"{type.Type.Name} ({type.PluginName})" : type.Type.Name, type));
        }

        return choices;
    }

    /// <summary>Opens the dialog for what was picked in the new-file menu.</summary>
    public void ShowNewFile(NewFileChoice choice)
    {
        if (choice.Type is null)
        {
            ShowNewNote();
            return;
        }

        _newFileType = choice.Type;
        ShowNewItem(NewItemKind.File);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isNewItemVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewItemPreview))]
    [NotifyCanExecuteChangedFor(nameof(CreateNewItemCommand))]
    private string newItemName = string.Empty;

    [ObservableProperty]
    private string? newItemError;

    /// <summary>True when the dialog is about a folder, which it marks with a folder's icon.</summary>
    public bool IsNewFolder => _newItemKind is NewItemKind.Folder or NewItemKind.RenameFolder;

    /// <summary>The dialog's heading: "New folder", "New note", "New" and a plugin's kind of file, or "Rename folder".</summary>
    public string NewItemTitle => _newItemKind switch
    {
        NewItemKind.Note => "New note",
        NewItemKind.File => "New " + _newFileType!.Type.Name,
        NewItemKind.RenameFolder => "Rename folder",
        _ => "New folder",
    };

    /// <summary>The label over the box.</summary>
    public string NewItemLabel => _newItemKind switch { NewItemKind.Note => "NOTE TITLE", NewItemKind.File => "FILE NAME", _ => "FOLDER NAME" };

    public string NewItemPlaceholder => _newItemKind switch { NewItemKind.Note => "e.g. Cabinet layout", NewItemKind.File => "e.g. Quarterly figures", _ => "e.g. Quotes" };

    /// <summary>The confirm button's text.</summary>
    public string NewItemButtonText => _newItemKind switch
    {
        NewItemKind.Note => "Create note",
        NewItemKind.File => "Create " + _newFileType!.Type.Name,
        NewItemKind.RenameFolder => "Rename folder",
        _ => "Create folder",
    };

    /// <summary>What it will be called on disk, or why the name can't be used.</summary>
    public string NewItemPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(NewItemName))
                return IsNewFolder ? "The folder name will appear here" : "The file name will appear here";

            var normalized = ProjectNaming.Normalize(NewItemBaseName());
            var problem = NewItemProblem(normalized);
            return problem ?? normalized + NewItemExtension();
        }
    }

    /// <summary>Where it will go, worded for the dialog: "in kitchen", or "in Home Renovation" at the top.</summary>
    public string NewItemLocation => _newItemKind == NewItemKind.RenameFolder
        ? $"\"{_renameFolderTitle}\" {InFolder(Path.GetDirectoryName(_renameFolderPath) ?? string.Empty)}"
        : InFolder(CurrentPath);

    private string InFolder(string path) => $"in {(path.Length == 0 ? Project.Name : FindNode(path, expand: false)?.Name ?? Path.GetFileName(path))}";

    [RelayCommand]
    public void ShowNewFolder() => ShowNewItem(NewItemKind.Folder);

    [RelayCommand]
    public void ShowNewNote() => ShowNewItem(NewItemKind.Note);

    private void ShowNewItem(NewItemKind kind)
    {
        _newItemKind = kind;
        NewItemName = string.Empty;
        NewItemError = null;
        foreach (var property in new[] { nameof(IsNewFolder), nameof(NewItemTitle), nameof(NewItemLabel), nameof(NewItemPlaceholder), nameof(NewItemButtonText), nameof(NewItemPreview), nameof(NewItemLocation) })
            OnPropertyChanged(property);
        IsNewItemVisible = true;
    }

    [RelayCommand]
    public void CancelNewItem() => IsNewItemVisible = false;

    /// <summary>The folder being renamed, relative to the project folder, and what the list called it when asked.</summary>
    private string _renameFolderPath = string.Empty;

    private string _renameFolderTitle = string.Empty;

    /// <summary>Opens the dialog to rename a folder of the list, holding the name it has now.</summary>
    public void ShowRenameFolder(FolderNode node)
    {
        if (!node.IsFolder || node.IsPlaceholder)
            return;

        _renameFolderPath = node.RelativePath;
        _renameFolderTitle = node.Name;
        ShowNewItem(NewItemKind.RenameFolder);
        NewItemName = node.Name;
    }

    [RelayCommand(CanExecute = nameof(CanCreateNewItem))]
    public async Task CreateNewItem()
    {
        // The tabs do the renaming, since another tab on this project may have a file in the folder open.
        if (_newItemKind == NewItemKind.RenameFolder)
        {
            if (NewItemName.Trim() == _renameFolderTitle)
                IsNewItemVisible = false;
            else
                await MainWindow.SendMessage(this, AppMessageConstants.RENAME_FOLDER, new FolderRenameRequest(_renameFolderPath, NewItemName.Trim()));

            return;
        }

        // The dialog stays open and can change while plugins are asked, so what was chosen is taken now.
        var kind = _newItemKind;
        var isNote = kind == NewItemKind.Note;
        var fileType = _newFileType;
        var parentPath = CurrentPath;
        var typed = NewItemName;
        var baseName = ProjectNaming.Normalize(NewItemBaseName());
        var extension = NewItemExtension();

        // A file of a plugin's kind is asked about like a note, then the plugin gives the empty file's bytes and Jot writes them.
        var veto = kind == NewItemKind.Folder
            ? await plugins.FolderCreatingAsync(new FolderCreatingArgs(Project.Name, Project.Path, parentPath, typed.Trim()))
            : await plugins.NoteCreatingAsync(new NoteCreatingArgs(Project.Name, Project.Path, parentPath, typed.Trim(), isNote ? NoteSource.Created : NoteSource.FileType));

        OperationResult result;
        if (veto is not null)
        {
            result = OperationResult.Refused(veto.Message);
        }
        else if (kind == NewItemKind.File)
        {
            var made = await pluginCatalog.CreateFileAsync(fileType!, new CreateFileArgs(fileType!.Type.Id, typed.Trim(), Project.Name, Project.Path, parentPath));
            result = made.Succeeded
                ? content.CreateFile(Project.Path, parentPath, typed, fileType.Type.Extension, made.Bytes!)
                : OperationResult.Refused(made.Error ?? "The plugin gave no file.");
        }
        else
        {
            result = isNote ? content.CreateNote(Project.Path, parentPath, typed) : content.CreateFolder(Project.Path, parentPath, typed);
        }

        if (!result.Succeeded)
        {
            NewItemError = result.Reason;
            return;
        }

        IsNewItemVisible = false;

        var newPath = Path.Combine(parentPath, baseName + extension);
        if (kind != NewItemKind.Folder)
            plugins.NoteCreated(NoteArgsFor(newPath));
        else
            plugins.FolderCreated(FolderArgsFor(newPath));

        // Show it: put it in the tree under the folder it was made in, and select it. A new note opens on the right.
        var created = content.List(Project.Path, parentPath).Entries
            .FirstOrDefault(x => x.RelativePath.Equals(newPath, StringComparison.OrdinalIgnoreCase));
        if (created is null || FindNode(parentPath) is not { } parent)
            return;

        // If the folder hasn't been read yet, opening it reads the new item along with the rest.
        parent.AddChild(created);
        _treeVersion++;
        parent.IsExpanded = true;

        if (FindNode(newPath, expand: false) is { } node)
            SelectedNode = node;

        // A new note is empty but for its title, so it opens ready to write in.
        if (isNote && DocumentPath?.Equals(newPath, StringComparison.OrdinalIgnoreCase) == true)
        {
            IsEditing = true;
            EditorFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool CanCreateNewItem() => NewItemProblem(ProjectNaming.Normalize(NewItemBaseName())) is null;

    /// <summary>Why the name can't be used. A folder can't be called "plugins"; a note or file can, as it is only a file.</summary>
    private string? NewItemProblem(string normalized) =>
        IsNewFolder ? ProjectNaming.GetFolderProblem(normalized) : ProjectNaming.GetProblem(normalized);

    /// <summary>What the file's name ends in: ".md" for a note, the plugin's ending for its kind of file (in lowercase), nothing for a folder.</summary>
    private string NewItemExtension() => _newItemKind switch
    {
        NewItemKind.Note => ProjectContentService.NoteExtension,
        NewItemKind.File => _newFileType!.Type.Extension.ToLowerInvariant(),
        _ => string.Empty,
    };

    /// <summary>The name the file or folder is made from: what was typed, less an ending the user added to it (".md", or ".xlsx").</summary>
    private string NewItemBaseName()
    {
        var name = NewItemName.Trim();
        var ending = _newItemKind switch { NewItemKind.Note => ProjectContentService.NoteExtension, NewItemKind.File => _newFileType!.Type.Extension, _ => string.Empty };
        return ending.Length > 0 && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase) ? name[..^ending.Length] : name;
    }

    #endregion

    #region Renaming a folder

    /// <summary>True while the open document's path is changing because a folder it is in was renamed: it is the same document.</summary>
    public bool IsFollowingRename { get; private set; }

    /// <summary>Where a folder will be once it has the name typed.</summary>
    private static string RenamedPath(string relativePath, string newName) =>
        Path.Combine(Path.GetDirectoryName(relativePath) ?? string.Empty, ProjectNaming.Normalize(newName));

    /// <summary>
    /// Asks the plugins whether a folder may be renamed, which to them is a move to the same folder under another name.
    /// Only the title changing is no move, so they aren't asked. False if one refuses, which is reported.
    /// </summary>
    public async Task<bool> MayRenameFolderAsync(string relativePath, string newName)
    {
        if (string.Equals(RenamedPath(relativePath, newName), relativePath, StringComparison.Ordinal))
            return true;

        // A running plugin's files are locked, so its folder can't be renamed from under it.
        if (PluginInUseWithin(relativePath) is { } plugin)
        {
            ReportRenameProblem($"This folder holds the plugin \"{plugin.Name}\", which Jot is using. Remove it in Administration first.");
            return false;
        }

        var veto = await plugins.NoteMovingAsync(new NoteMovingArgs(Project.Name, Project.Path, relativePath, FullPathFor(relativePath), Path.GetDirectoryName(relativePath) ?? string.Empty));
        if (veto is not null)
            ReportRenameProblem(veto.Message);

        return veto is null;
    }

    /// <summary>Renames a folder. Every page on the project must have held saving first.</summary>
    /// <returns>Where the folder is now, or null if it couldn't be renamed, which is reported.</returns>
    public string? RenameFolder(string relativePath, string newName)
    {
        var result = content.RenameFolder(Project.Path, relativePath, newName);
        if (!result.Succeeded)
        {
            ReportRenameProblem(result.Reason ?? "Jot couldn't rename the folder.");
            return null;
        }

        IsNewItemVisible = false;
        PageError = null;
        if (result.Reason is not null)
            ShowToast(result.Reason);

        var newPath = RenamedPath(relativePath, newName);
        if (!string.Equals(newPath, relativePath, StringComparison.Ordinal))
            plugins.NoteMoved(new NoteMovedArgs(Project.Name, Project.Path, newPath, FullPathFor(newPath), relativePath));

        return newPath;
    }

    /// <summary>Says why a folder wasn't renamed: in the dialog, or in passing if the user has closed it.</summary>
    private void ReportRenameProblem(string reason)
    {
        if (IsNewItemVisible && _newItemKind == NewItemKind.RenameFolder)
            NewItemError = reason;
        else
            ShowToast(reason);
    }

    /// <summary>
    /// After a rename, whether or not it worked. If it did, the open document, the open folders and the selection are
    /// followed to the new path, keeping anything typed and not yet saved. Then saving carries on.
    /// </summary>
    /// <param name="newPath">Where the folder is now, or null if it wasn't renamed.</param>
    public void FinishFolderRename(string oldPath, string? newPath, bool held)
    {
        string Remap(string path) => newPath is not null && IsWithin(path, oldPath) ? newPath + path[oldPath.Length..] : path;

        if (DocumentPath is { } document)
        {
            IsFollowingRename = true;
            DocumentPath = Remap(document);
            IsFollowingRename = false;
        }

        if (_announcedNote is { } announced)
            _announcedNote = Remap(announced);

        // Moved before saving is let go, so what is waiting to be saved goes to the new place.
        if (held)
            ReleaseSaving();

        if (newPath is null)
            return;

        RebuildTree(Remap, keepEdits: true);
        if (DocumentPath is not { } open)
            return;

        // The folder it is in may not be open in the list, which is where the title would otherwise come from.
        if (IsMarkdownDocument)
            UpdateTitleFromFile(open);

        // A link naming the folder may now lead somewhere else, or nowhere.
        if (IsRenderedView)
            RenderedText = ForDisplay(DocumentText);
    }

    #endregion

    /// <summary>Finds a folder or file in the tree by opening each folder on the way down to it. Null if it isn't there.</summary>
    private FolderNode? FindNode(string relativePath, bool expand = true)
    {
        var node = _root;
        foreach (var segment in relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (expand)
                node.IsExpanded = true;

            node = node.Children.FirstOrDefault(x => !x.IsPlaceholder && x.FolderName.Equals(segment, StringComparison.OrdinalIgnoreCase));
            if (node is null)
                return null;
        }

        return node;
    }
}
