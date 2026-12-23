using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.App.Support.Constants;
using Jot.Plugins;
using Jot.Services.Plugins.Models;
using Jot.Services.Support;
using Jot.Services.Projects;
using Jot.Services.Projects.Implementations;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>What the open dialog is making.</summary>
    private enum NewItemKind { Folder, Note, File, RenameFolder, RenameFile }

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
        NewItemKind.RenameFile => "Rename file",
        _ => "New folder",
    };

    /// <summary>The label over the box.</summary>
    public string NewItemLabel => _newItemKind switch { NewItemKind.Note => "NOTE TITLE", NewItemKind.File or NewItemKind.RenameFile => "FILE NAME", _ => "FOLDER NAME" };

    public string NewItemPlaceholder => _newItemKind switch { NewItemKind.Note => "e.g. Cabinet layout", NewItemKind.File => "e.g. Quarterly figures", _ => "e.g. Quotes" };

    /// <summary>The confirm button's text.</summary>
    public string NewItemButtonText => _newItemKind switch
    {
        NewItemKind.Note => "Create note",
        NewItemKind.File => "Create " + _newFileType!.Type.Name,
        NewItemKind.RenameFolder => "Rename folder",
        NewItemKind.RenameFile => "Rename file",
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
    public string NewItemLocation => _newItemKind is NewItemKind.RenameFolder or NewItemKind.RenameFile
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

    /// <summary>What the file being renamed ends in, which it keeps: ".md", ".xlsx".</summary>
    private string _renameFileExtension = string.Empty;

    /// <summary>Opens the dialog to rename a file of the list, holding the name it has now less its ending.</summary>
    public void ShowRenameFile(FolderNode node)
    {
        if (!node.IsFile)
            return;

        _renameFolderPath = node.RelativePath;
        _renameFolderTitle = node.FolderName;
        _renameFileExtension = Path.GetExtension(node.FolderName);
        ShowNewItem(NewItemKind.RenameFile);
        NewItemName = Path.GetFileNameWithoutExtension(node.FolderName);
    }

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

        if (_newItemKind == NewItemKind.RenameFile)
        {
            if (FileNameFor(_renameFolderPath, NewItemName) == Path.GetFileName(_renameFolderPath))
                IsNewItemVisible = false;
            else
                await MainWindow.SendMessage(this, AppMessageConstants.RENAME_FILE, new FileRenameRequest(_renameFolderPath, NewItemName.Trim()));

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
        ForgetLinks();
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

    public async Task CopyIntoNewFolderAsync(FolderNode source)
    {
        if (!source.IsFile)
            return;

        // Save this file first if it is the one being edited.
        if (string.Equals(DocumentPath, source.RelativePath, StringComparison.OrdinalIgnoreCase)
            && !await TrySaveAsync(force: false))
            return;

        var parent = FolderOf(source);
        var name = Path.GetFileNameWithoutExtension(source.FolderName);
        var folder = Path.Combine(parent, name);
        var projectPath = Project.Path;
        var veto = await plugins.FolderCreatingAsync(new FolderCreatingArgs(Project.Name, projectPath, parent, name))
            ?? await plugins.NoteCreatingAsync(new NoteCreatingArgs(Project.Name, projectPath, folder, source.FolderName, NoteSource.Imported));
        if (veto is not null)
        {
            ShowToast(veto.Message);
            return;
        }

        var result = await Task.Run(() => content.CopyIntoNewFolder(projectPath, source.RelativePath));
        if (!result.Succeeded || result.SavedPath is null)
        {
            ShowToast(result.Reason ?? $"Jot couldn't copy \"{source.FolderName}\".");
            return;
        }

        plugins.FolderCreated(FolderArgsFor(folder));
        plugins.NoteCreated(NoteArgsFor(Path.GetRelativePath(projectPath, result.SavedPath)));
        RebuildTree(alsoExpand: folder, keepEdits: true);
        ShowToast($"Copied to \"{name}\".", good: true);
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
        NewItemKind.RenameFile => _renameFileExtension,
        _ => string.Empty,
    };

    /// <summary>The name the file or folder is made from: what was typed, less an ending the user added to it (".md", or ".xlsx").</summary>
    private string NewItemBaseName()
    {
        var name = NewItemName.Trim();
        var ending = _newItemKind switch { NewItemKind.Note => ProjectContentService.NoteExtension, NewItemKind.File => _newFileType!.Type.Extension, NewItemKind.RenameFile => _renameFileExtension, _ => string.Empty };
        return ending.Length > 0 && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase) ? name[..^ending.Length] : name;
    }
}
