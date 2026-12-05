using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Models;
using NRS.Mvvm.Support.Constants;
using NRS.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.Services.Projects;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

/// <summary>
/// The project the user chose on the Projects page: its folders and files as a tree on the left, and the open
/// document on the right. A new one is built each time a project is opened.
/// </summary>
public partial class ProjectViewModel(ISendMessage mainWindow, ProjectInfo project, IProjectContentService content, IProjectService projectService) : PageViewModel(mainWindow)
{
    private FolderNode _root = null!;

    /// <summary>True while the tree's selection is being set from code, so it isn't handled twice.</summary>
    private bool _selecting;

    public ProjectInfo Project { get; private set; } = project;

    public string Name => Project.Name;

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
    public void CommitRename() => Commit(keepOpenOnError: true);

    /// <summary>Clicking away saves too. If it is refused there is nothing to keep open, so the reason goes on the page.</summary>
    public void EndRename() => Commit(keepOpenOnError: false);

    private void Commit(bool keepOpenOnError)
    {
        // Enter closes the box, which can also end its focus; the second call finds nothing to do.
        if (!IsRenaming)
            return;

        var newName = RenameText.Trim();
        if (newName == Project.Name)
        {
            CancelRename();
            return;
        }

        var result = projectService.RenameProject(Project, newName);
        if (!result.Succeeded)
        {
            if (keepOpenOnError)
            {
                RenameError = result.Reason;
            }
            else
            {
                PageError = result.Reason;
                CancelRename();
            }

            return;
        }

        IsRenaming = false;
        RenameError = null;
        PageError = null;

        Project = Project with { Name = newName };
        OnPropertyChanged(nameof(Name));
        _root.Name = newName;
        UpdateDocumentLocation();

        _ = MainWindow.SendMessage(this, AppMessageConstants.PROJECT_RENAMED, Project);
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

    /// <summary>The document's text, exactly as it is in the file.</summary>
    [ObservableProperty]
    private string documentText = string.Empty;

    /// <summary>Why the document can't be shown, when it can't.</summary>
    [ObservableProperty]
    private string? documentError;

    #endregion

    /// <summary>Set when something couldn't be done, such as adding a settings file to a folder.</summary>
    [ObservableProperty]
    private string? pageError;

    public override Task Initialize()
    {
        ScanForNewFolders();
        BuildTree();
        return Task.CompletedTask;
    }

    partial void OnSelectedNodeChanged(FolderNode? value)
    {
        if (_selecting || value is not { IsPlaceholder: false })
            return;

        CurrentPath = FolderOf(value);
        if (value.IsFile)
            OpenDocument(value.RelativePath, value.Name);
    }

    /// <summary>The folder a node is, or the folder a file is in.</summary>
    private static string FolderOf(FolderNode node) =>
        node.IsFolder ? node.RelativePath : Path.GetDirectoryName(node.RelativePath) ?? string.Empty;

    private void BuildTree()
    {
        var hasChildren = content.List(Project.Path, string.Empty).Entries.Count > 0;
        _root = new FolderNode(content, Project.Path, Project.Name, Path.GetFileName(Project.Path), string.Empty, true, hasChildren) { IsExpanded = true };
        _selecting = true;
        Tree = [_root];
        SelectedNode = _root;
        CurrentPath = string.Empty;
        _selecting = false;
    }

    /// <summary>Shows a file on the right, as plain text.</summary>
    private void OpenDocument(string relativePath, string title)
    {
        var file = content.ReadFile(Project.Path, relativePath);

        DocumentPath = relativePath;
        DocumentTitle = title;
        DocumentText = file.Text ?? string.Empty;
        DocumentError = file.Error;
        UpdateDocumentLocation();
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

    /// <summary>Reads everything again, for changes made outside Jot, and stays where it was if that is still there.</summary>
    [RelayCommand]
    public void Refresh()
    {
        // An explicit refresh asks again about folders the user said "Not now" to.
        _skipped.Clear();
        _reviewDone = 0;
        ScanForNewFolders();
        RebuildTree();
    }

    /// <summary>Reads the tree again, keeping the same folders open, the same item selected and the same document open where they still exist.</summary>
    private void RebuildTree()
    {
        var selectedPath = SelectedNode is { IsPlaceholder: false } selected ? selected.RelativePath : string.Empty;
        var expanded = new List<string>();
        CollectExpanded(_root, expanded);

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

        // The document is read again either way: it may have been changed, or removed, meanwhile.
        if (DocumentPath is null)
            return;

        if (File.Exists(Path.Combine(Project.Path, DocumentPath)))
            OpenDocument(DocumentPath, FindNode(DocumentPath, expand: false)?.Name ?? Path.GetFileName(DocumentPath));
        else
            CloseDocument();
    }

    private void CloseDocument()
    {
        DocumentPath = null;
        DocumentTitle = string.Empty;
        DocumentLocation = string.Empty;
        DocumentText = string.Empty;
        DocumentError = null;
    }


    #region Folders made outside Jot

    /// <summary>Folders found without a settings file and with a name that breaks the rules, waiting for the user to decide.</summary>
    private readonly Queue<ProjectEntry> _reviewQueue = new();

    /// <summary>Folders the user chose "Not now" for. Left alone until the project is opened again or refreshed.</summary>
    private readonly HashSet<string> _skipped = new(StringComparer.OrdinalIgnoreCase);

    private ProjectEntry? _reviewing;
    private int _reviewDone;

    [ObservableProperty]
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
    public void RenameReviewed() => FinishReview(ReviewNewName);

    /// <summary>Gives the folder its settings file and leaves its name alone.</summary>
    [RelayCommand]
    public void KeepReviewedName() => FinishReview(null);

    /// <summary>Decides nothing: the folder is offered again when the project is next opened or refreshed.</summary>
    [RelayCommand]
    public void SkipReviewed()
    {
        if (_reviewing is not null)
            _skipped.Add(_reviewing.RelativePath);

        _reviewDone++;
        ShowNextReview();
    }

    private bool CanRenameReviewed() => ProjectNaming.GetProblem(ProjectNaming.Normalize(ReviewNewName)) is null;

    private void FinishReview(string? newFolderName)
    {
        if (_reviewing is null)
            return;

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
        return ProjectNaming.GetProblem(normalized) ?? normalized;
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

    #region New folder or note

    /// <summary>What the open dialog is making.</summary>
    private enum NewItemKind { Folder, Note }

    private NewItemKind _newItemKind;

    [ObservableProperty]
    private bool isNewItemVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewItemPreview))]
    [NotifyCanExecuteChangedFor(nameof(CreateNewItemCommand))]
    private string newItemName = string.Empty;

    [ObservableProperty]
    private string? newItemError;

    public bool IsNewNote => _newItemKind == NewItemKind.Note;

    /// <summary>The dialog's heading: "New folder" or "New note".</summary>
    public string NewItemTitle => _newItemKind == NewItemKind.Note ? "New note" : "New folder";

    /// <summary>The label over the box.</summary>
    public string NewItemLabel => _newItemKind == NewItemKind.Note ? "NOTE TITLE" : "FOLDER NAME";

    public string NewItemPlaceholder => _newItemKind == NewItemKind.Note ? "e.g. Cabinet layout" : "e.g. Quotes";

    /// <summary>The confirm button's text.</summary>
    public string NewItemButtonText => _newItemKind == NewItemKind.Note ? "Create note" : "Create folder";

    /// <summary>What it will be called on disk, or why the name can't be used.</summary>
    public string NewItemPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(NewItemName))
                return _newItemKind == NewItemKind.Note ? "The file name will appear here" : "The folder name will appear here";

            var normalized = ProjectNaming.Normalize(NewItemBaseName());
            var problem = ProjectNaming.GetProblem(normalized);
            return problem ?? (_newItemKind == NewItemKind.Note ? normalized + ProjectContentService.NoteExtension : normalized);
        }
    }

    /// <summary>Where it will go, worded for the dialog: "in kitchen", or "in Home Renovation" at the top.</summary>
    public string NewItemLocation => $"in {(CurrentPath.Length == 0 ? Project.Name : FindNode(CurrentPath, expand: false)?.Name ?? Path.GetFileName(CurrentPath))}";

    [RelayCommand]
    public void ShowNewFolder() => ShowNewItem(NewItemKind.Folder);

    [RelayCommand]
    public void ShowNewNote() => ShowNewItem(NewItemKind.Note);

    private void ShowNewItem(NewItemKind kind)
    {
        _newItemKind = kind;
        NewItemName = string.Empty;
        NewItemError = null;
        foreach (var property in new[] { nameof(IsNewNote), nameof(NewItemTitle), nameof(NewItemLabel), nameof(NewItemPlaceholder), nameof(NewItemButtonText), nameof(NewItemPreview), nameof(NewItemLocation) })
            OnPropertyChanged(property);
        IsNewItemVisible = true;
    }

    [RelayCommand]
    public void CancelNewItem() => IsNewItemVisible = false;

    [RelayCommand(CanExecute = nameof(CanCreateNewItem))]
    public void CreateNewItem()
    {
        var isNote = _newItemKind == NewItemKind.Note;
        var result = isNote
            ? content.CreateNote(Project.Path, CurrentPath, NewItemName)
            : content.CreateFolder(Project.Path, CurrentPath, NewItemName);
        if (!result.Succeeded)
        {
            NewItemError = result.Reason;
            return;
        }

        IsNewItemVisible = false;

        // Show it: put it in the tree under the folder it was made in, and select it. A new note opens on the right.
        var baseName = ProjectNaming.Normalize(NewItemBaseName());
        var newPath = Path.Combine(CurrentPath, isNote ? baseName + ProjectContentService.NoteExtension : baseName);
        var created = content.List(Project.Path, CurrentPath).Entries
            .FirstOrDefault(x => x.RelativePath.Equals(newPath, StringComparison.OrdinalIgnoreCase));
        if (created is null || FindNode(CurrentPath) is not { } parent)
            return;

        // If the folder hasn't been read yet, opening it reads the new item along with the rest.
        parent.AddChild(created);
        parent.IsExpanded = true;

        if (FindNode(newPath, expand: false) is { } node)
            SelectedNode = node;
    }

    private bool CanCreateNewItem() => ProjectNaming.GetProblem(ProjectNaming.Normalize(NewItemBaseName())) is null;

    /// <summary>The name the file or folder is made from: what was typed, less a ".md" the user added to a note's name.</summary>
    private string NewItemBaseName()
    {
        var name = NewItemName.Trim();
        return _newItemKind == NewItemKind.Note && name.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^ProjectContentService.NoteExtension.Length]
            : name;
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
