using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.App.Support.Constants;
using Jot.Plugins;
using Jot.Services.Support;
using Jot.Services.Projects;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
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

    /// <summary>True while the open document's path is changing because it, or a folder it is in, was renamed or moved: it is the same document.</summary>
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

    /// <summary>The name a file will have when it is given <paramref name="typed"/>: made as a new file's name is, and ending as the file does.</summary>
    private static string FileNameFor(string relativePath, string typed)
    {
        var extension = Path.GetExtension(relativePath);
        typed = typed.Trim();
        if (extension.Length > 0 && typed.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            typed = typed[..^extension.Length];

        return Jot.Services.Projects.ProjectNaming.Normalize(typed) + extension;
    }

    /// <summary>
    /// Asks the plugins whether a file may be renamed, which to them is a move to the same folder under another name.
    /// False if one refuses, which is reported.
    /// </summary>
    public async Task<bool> MayRenameFileAsync(string relativePath, string newName)
    {
        if (string.Equals(FileNameFor(relativePath, newName), Path.GetFileName(relativePath), StringComparison.Ordinal))
            return true;

        var veto = await plugins.NoteMovingAsync(new NoteMovingArgs(Project.Name, Project.Path, relativePath, FullPathFor(relativePath), Path.GetDirectoryName(relativePath) ?? string.Empty));
        if (veto is not null)
            ReportRenameProblem(veto.Message);

        return veto is null;
    }

    /// <summary>Renames a file. Every page on the project must have held saving first.</summary>
    /// <returns>Where the file is now, or null if it couldn't be renamed, which is reported.</returns>
    public string? RenameFile(string relativePath, string newName)
    {
        var result = content.RenameFile(Project.Path, relativePath, newName);
        if (!result.Succeeded)
        {
            ReportRenameProblem(result.Reason ?? "Jot couldn't rename the file.");
            return null;
        }

        IsNewItemVisible = false;
        PageError = null;
        if (result.Reason is not null)
            ShowToast(result.Reason, good: !result.Reason.Contains("couldn't", StringComparison.Ordinal));

        var newPath = Path.Combine(Path.GetDirectoryName(relativePath) ?? string.Empty, FileNameFor(relativePath, newName));
        if (!string.Equals(newPath, relativePath, StringComparison.Ordinal))
            plugins.NoteMoved(new NoteMovedArgs(Project.Name, Project.Path, newPath, FullPathFor(newPath), relativePath));

        return newPath;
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
            ShowToast(result.Reason, good: !result.Reason.Contains("couldn't", StringComparison.Ordinal));

        var newPath = RenamedPath(relativePath, newName);
        if (!string.Equals(newPath, relativePath, StringComparison.Ordinal))
            plugins.NoteMoved(new NoteMovedArgs(Project.Name, Project.Path, newPath, FullPathFor(newPath), relativePath));

        return newPath;
    }

    /// <summary>Says why a folder wasn't renamed: in the dialog, or in passing if the user has closed it.</summary>
    private void ReportRenameProblem(string reason)
    {
        if (IsNewItemVisible && _newItemKind is NewItemKind.RenameFolder or NewItemKind.RenameFile)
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
}
