using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Jot.Plugins;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Models;
using Jot.Services.Text;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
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
        {
            DrawNote();
            UpdatePlainViewText();
            UpdateTablePreview();
        }
    }

    private bool _drawingHeld;
    private bool _drawingDue;

    /// <summary>
    /// Set by the view while a table is being edited where it stands in the formatted view. Drawing the note again would take
    /// the table away at each key, so it waits until this is over.
    /// </summary>
    public bool HoldDrawing
    {
        get => _drawingHeld;
        set
        {
            _drawingHeld = value;
            if (!value && _drawingDue && IsRenderedView)
                DrawNote();
        }
    }

    private void DrawNote()
    {
        _drawingDue = HoldDrawing;
        if (!HoldDrawing)
            RenderedText = ForDisplay(DocumentText);
    }

    /// <summary>
    /// What a text file that isn't a note shows when it is read: the text itself, or the text as a plugin lays it out (JSON
    /// with indentation). The editor and the file keep the text as written.
    /// </summary>
    [ObservableProperty]
    private string plainViewText = string.Empty;

    private int _plainViewVersion;

    /// <summary>The open file is one whose levels of indentation are coloured when it is read. Worked out when it is opened.</summary>
    private bool _levelFormat;

    /// <summary>How deep each line of <see cref="PlainViewText"/> is, for colouring its levels. Null when the file isn't one that is coloured, or has no indentation.</summary>
    [ObservableProperty]
    private IndentLevels.Result? plainViewLevels;

    partial void OnPlainViewTextChanged(string value) => RefreshLevels();

    private void RefreshLevels() =>
        PlainViewLevels = _levelFormat && !IsEditing ? IndentLevels.Of(PlainViewText) : null;

    private void UpdatePlainViewText()
    {
        PlainViewText = DocumentText;
        RefreshLevels();
        var version = ++_plainViewVersion;
        if (IsMarkdownDocument || DocumentPath is not { } path || DocumentError is not null || DocumentText.Length == 0)
            return;

        var extension = Path.GetExtension(path);
        if (extension.Length == 0)
            return;

        _ = LayOutAsync(Path.Combine(Project.Path, Path.GetDirectoryName(path) ?? string.Empty), extension, DocumentText, version);
    }

    private async Task LayOutAsync(string folder, string extension, string text, int version)
    {
        var formatted = await pluginCatalog.FormatForReadingAsync(folder, extension, text);
        if (version == _plainViewVersion && formatted is not null && !IsEditing)
            PlainViewText = formatted;
    }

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
        {
            DrawNote();
            UpdatePlainViewText();
            UpdateTablePreview();
        }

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
    public bool CanEdit => HasDocument && DocumentError is null && !IsMedia && !IsSpreadsheet && !IsHtml && !IsViewerPage && !IsUnshownFile;

    /// <summary>The open document is a note whose title can be changed.</summary>
    public bool CanRenameNote => IsMarkdownDocument && DocumentError is null;

    /// <summary>The title is a button that turns into a box to rename the note.</summary>
    public bool IsNoteTitleButton => CanRenameNote && !IsRenamingNote;

    /// <summary>The title is just text: the document isn't a note.</summary>
    public bool IsPlainTitle => !CanRenameNote;

    /// <summary>The Download button. A file that couldn't be drawn can still be copied out and tried elsewhere.</summary>
    public bool CanDownload => IsMedia || IsSpreadsheet || IsHtml || IsViewerPage || IsUnshownFile;

    public bool IsEditorVisible => CanEdit && IsEditing;

    /// <summary>The Table button is offered while a note is being edited.</summary>
    public bool CanInsertTable => IsEditorVisible && IsMarkdownDocument;

    /// <summary>A Markdown note, shown formatted.</summary>
    public bool IsRenderedView => CanEdit && !IsEditing && (IsMarkdownDocument || ShowsTable);

    /// <summary>Some other file, shown as it is in the file.</summary>
    public bool IsPlainView => CanEdit && !IsEditing && !IsMarkdownDocument && !ShowsTable;

    /// <summary>The button that switches between editing and viewing: it names what clicking it does.</summary>
    public string ModeButtonText => !IsEditing ? "Edit" : IsMarkdownDocument ? "Preview" : "Done";

    public string SaveStatus => IsDirty ? "Unsaved changes" : string.Empty;

    private void RaiseViewState()
    {
        foreach (var property in new[] { nameof(IsMarkdownDocument), nameof(DocumentFolderPath), nameof(CanEdit), nameof(IsEditorVisible), nameof(IsRenderedView), nameof(IsPlainView), nameof(ModeButtonText), nameof(IsMedia), nameof(IsMediaView), nameof(IsSpreadsheet), nameof(HasNoViewer), nameof(IsUnshownFile), nameof(IsTableFormat), nameof(ShowsTable), nameof(CanSwitchTableView), nameof(UnshownMessage), nameof(IsProgram), nameof(CanOpenUnshown), nameof(IsHtml), nameof(IsHtmlView), nameof(IsHtmlVisible), nameof(IsViewerPage), nameof(CanOpenInApp), nameof(CanDownload), nameof(CanRenameNote), nameof(IsNoteTitleButton), nameof(IsPlainTitle), nameof(IsDocumentStarred), nameof(CanStar), nameof(CanInsertTable) })
            OnPropertyChanged(property);
    }

    /// <summary>Switches between editing the document and viewing it. Leaving edit mode saves.</summary>
    [RelayCommand]
    public async Task ToggleEdit()
    {
        // A table has its own way of being edited: the grid.
        if (!IsEditing && ShowsTable)
        {
            AskForTableGrid();
            return;
        }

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

            // Written off the UI thread, since a synced or network folder can be slow and Jot must stay responsive. What was
            // typed in the meantime is not part of this save: it is what is in the box now that counts afterwards.
            var text = DocumentText;
            var projectPath = Project.Path;
            DateTime? expected = force ? null : _fileWriteUtc;
            var (result, entry) = await Task.Run(() =>
            {
                var written = content.WriteFile(projectPath, path, text, expected);
                if (!written.Succeeded)
                    return (written, null);

                // A picture tidied away while nothing used it comes back with the text that uses it, by an undo or a paste.
                PictureCleanup.Restore(projectPath, text);
                return (written, EntryOf(path, projectPath));
            });

            // Gone on to another document while it was written: the file is saved, and what is on screen isn't this.
            if (!string.Equals(DocumentPath, path, StringComparison.OrdinalIgnoreCase))
                return result.Succeeded;

            if (!result.Succeeded)
            {
                SaveError = result.Reason;
                IsConflict = result.Conflict;
                return false;
            }

            _savedText = text;
            _fileWriteUtc = result.LastWriteUtc;
            IsDirty = !string.Equals(DocumentText, text, StringComparison.Ordinal);
            if (IsDirty)
                RestartAutosave();

            SaveError = null;
            IsConflict = false;
            ApplyTitle(path, entry);
            plugins.NoteUpdated(note);
            return true;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    /// <summary>A note is listed by its first heading, which an edit may have changed.</summary>
    private void UpdateTitleFromFile(string path) => ApplyTitle(path, EntryOf(path));

    /// <summary>How the file is listed in its folder now, or null if it isn't. Reads only that file, not the folder.</summary>
    private ProjectEntry? EntryOf(string path, string? projectPath = null) =>
        content.Describe(projectPath ?? Project.Path, path);

    private void ApplyTitle(string path, ProjectEntry? entry)
    {
        if (entry is null)
            return;

        ForgetLinks();
        DocumentTitle = entry.DisplayName;
        if (FindNode(path, expand: false) is { } node)
        {
            node.Name = entry.DisplayName;
            _treeVersion++;
        }
    }

    /// <summary>Saves any unsaved edits before leaving the page. If they can't be saved, the user stays to see why.</summary>
    public override Task<bool> CanNavigateAwayAsync() => TrySaveAsync(force: false).AsTask();

    /// <summary>Reads a file and shows it on the right. Whatever was open before is let go: save it first.</summary>
    private void OpenDocument(string relativePath, string title)
    {
        IsRenamingNote = false;
        NoteRenameError = null;
        _autosave?.Stop();
        ClearMedia();
        _viewer = FindViewer(relativePath);
        _unshown = _viewer is null && IsUnshown(relativePath);
        _tableFormat = _viewer is null && !_unshown && IsTable(relativePath);
        _levelFormat = _viewer is null && !_unshown && IsLevel(relativePath);

        if (_viewer is not null || _unshown || FileKinds.Of(relativePath) is FileKind.Image or FileKind.Pdf or FileKind.Spreadsheet or FileKind.Html)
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

        // Editing carries from note to note, which are written all the time. Any other file is read more than it is
        // written, so it opens to be read, whatever the file before was doing.
        if (!IsMarkdownDocument)
            IsEditing = false;

        // The text may be the same as the last document's, which leaves the handlers unheard.
        UpdatePlainViewText();
        UpdateTablePreview();
        RaiseViewState();
    }

    /// <summary>
    /// Reads the open document again if something else has changed the file: a workbook saved in Excel, or a note synced
    /// from another computer. Called when the window is brought back to the front. Unsaved edits are never thrown away:
    /// saving them reports the clash instead.
    /// </summary>
    public void ReloadIfChangedOnDisk()
    {
        // Coming back to the window, other programs may have added, renamed or retitled files.
        ForgetLinks();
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
        var known = IsMedia || IsSpreadsheet || IsHtml || IsViewerPage || IsUnshownFile ? _mediaWriteUtc : _fileWriteUtc;
        try
        {
            return File.GetLastWriteTimeUtc(fullPath) != known;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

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

        // What was just open may now be the first thing to go back to.
        RefreshStart();
    }
}
