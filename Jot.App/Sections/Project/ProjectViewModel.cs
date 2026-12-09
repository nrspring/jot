using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

/// <summary>
/// An open project: its folders and files as a tree on the left, and the open
/// document on the right. Each project tab has its own.
/// </summary>
public partial class ProjectViewModel(ISendMessage mainWindow, ProjectInfo project, IProjectContentService content, IProjectService projectService, IPluginDispatcher plugins, IPluginCatalog pluginCatalog, IRecentNotes recentNotes) : PageViewModel(mainWindow)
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

    /// <summary>Asks for a file of the list to be opened in a tab of its own.</summary>
    public Task OpenInNewTab(FolderNode node) =>
        MainWindow.SendMessage(this, AppMessageConstants.OPEN_IN_NEW_TAB, node.RelativePath);

    /// <summary>Where a file or folder of the list is on this PC.</summary>
    public string FullPathOf(FolderNode node) => FullPathFor(node.RelativePath);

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

    /// <summary>Set when something couldn't be done, such as adding a settings file to a folder.</summary>
    [ObservableProperty]
    private string? pageError;

    [RelayCommand]
    public void DismissPageError() => PageError = null;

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
}
