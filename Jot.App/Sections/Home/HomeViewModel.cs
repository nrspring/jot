using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Support;
using Jot.Services.Projects;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Home;

public partial class HomeViewModel(
    ISendMessage mainWindow,
    ISettingsService settingsService,
    IProjectService projectService,
    IProjectContentService content,
    IPluginDispatcher plugins,
    IPluginCatalog pluginCatalog,
    IRecentNotes recentNotes) : PageViewModel(mainWindow)
{
    /// <summary>Folders found without a settings file and with a name that breaks the rules, waiting for the user to decide.</summary>
    private readonly Queue<ProjectInfo> _reviewQueue = new();

    /// <summary>Folders the user chose "Not now" for. Left alone until the next launch or an explicit refresh.</summary>
    private readonly HashSet<string> _skipped = new(StringComparer.OrdinalIgnoreCase);

    private ProjectInfo? _reviewing;
    private int _reviewTotal;
    private int _reviewIndex;

    /// <summary>The parent folder, shown under the page title.</summary>
    public string NotesRoot => settingsService.NotesRoot ?? string.Empty;

    /// <summary>One per subfolder of the notes folder.</summary>
    [ObservableProperty]
    private ObservableCollection<ProjectInfo> projects = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectCountText))]
    [NotifyPropertyChangedFor(nameof(ShowsCards))]
    [NotifyPropertyChangedFor(nameof(ShowsRecent))]
    private bool hasNoProjects = true;

    /// <summary>"1 project", "4 projects".</summary>
    public string ProjectCountText => Projects.Count == 1 ? "1 project" : $"{Projects.Count} projects";

    /// <summary>Set when something on the page could not be done, such as adding a settings file to a folder.</summary>
    [ObservableProperty]
    private string? pageError;

    public override Task Initialize()
    {
        Refresh();
        return Task.CompletedTask;
    }

    /// <summary>Looks again, including at folders the user said "Not now" to.</summary>
    [RelayCommand]
    public void Refresh()
    {
        _skipped.Clear();
        Scan();
        if (IsSearching)
            _ = SearchAsync(TimeSpan.Zero);
    }

    /// <summary>Looks again on coming back to the list, which may be out of date. A question that is open is left as it is.</summary>
    public void Reload()
    {
        if (!IsReviewVisible && !IsNewProjectVisible)
            Scan();
    }

    /// <summary>
    /// Lists the projects, and deals with any folders made outside Jot: a folder that already follows the naming
    /// rules just gets its settings file, and one that doesn't is queued so the user can decide about a rename.
    /// </summary>
    private void Scan()
    {
        var failures = new List<string>();
        var found = projectService.GetProjects();
        var changed = false;

        _reviewQueue.Clear();
        foreach (var project in found.Where(x => !x.IsRegistered))
        {
            if (!ProjectNaming.IsStandard(project.FolderName))
            {
                if (!_skipped.Contains(project.Path))
                    _reviewQueue.Enqueue(project);

                continue;
            }

            var result = projectService.AdoptProject(project, null);
            if (result.Succeeded)
                changed = true;
            else
                failures.Add(result.Reason ?? project.FolderName);
        }

        PageError = failures.Count == 0 ? null : string.Join(" ", failures);
        ShowProjects(changed ? projectService.GetProjects() : found);

        _reviewTotal = _reviewQueue.Count;
        _reviewIndex = 0;
        ShowNextReview();
    }

    /// <summary>Opens the project's own page.</summary>
    [RelayCommand]
    public Task OpenProject(ProjectInfo project) =>
        MainWindow.SendMessage(this, AppMessageConstants.OPEN_PROJECT, project);

    private void ShowProjects(IEnumerable<ProjectInfo> found)
    {
        Projects = new ObservableCollection<ProjectInfo>(found);
        HasNoProjects = Projects.Count == 0;
        OnPropertyChanged(nameof(ProjectCountText));
        ShowRecent();
    }

    private const int RecentShown = 6;

    /// <summary>The files opened most recently, newest first, to go straight back to. Only those of projects listed here.</summary>
    public ObservableCollection<RecentRow> Recent { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRecent))]
    private bool hasRecent;

    /// <summary>True when there are recent files to offer, and the cards (not search results) are showing.</summary>
    public bool ShowsRecent => HasRecent && ShowsCards;

    private void ShowRecent()
    {
        Recent.Clear();
        foreach (var note in recentNotes.Latest(30))
        {
            // Opened in a project that has since been renamed, moved out of the notes folder or removed: not offered.
            if (Projects.FirstOrDefault(x => x.Path.Equals(note.ProjectPath, StringComparison.OrdinalIgnoreCase)) is not { } project)
                continue;

            Recent.Add(new RecentRow(project, note.RelativePath, note.Title, note.OpenedAt));
            if (Recent.Count == RecentShown)
                break;
        }

        HasRecent = Recent.Count > 0;
    }

    /// <summary>Opens a recent file in a tab of its own, next to this list, which stays as it is.</summary>
    [RelayCommand]
    public Task OpenRecent(RecentRow row) =>
        MainWindow.SendMessage(this, AppMessageConstants.OPEN_SEARCH_RESULT, new SearchOpenRequest(row.Project, row.RelativePath, []));

    #region New project

    [ObservableProperty]
    private bool isNewProjectVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewProjectFolderPreview))]
    [NotifyCanExecuteChangedFor(nameof(CreateProjectCommand))]
    private string newProjectName = string.Empty;

    [ObservableProperty]
    private string? newProjectError;

    /// <summary>What the folder will be called, or why the name can't be used.</summary>
    public string NewProjectFolderPreview => DescribeFolder(NewProjectName);

    [RelayCommand]
    public void ShowNewProject()
    {
        NewProjectName = string.Empty;
        NewProjectError = null;
        IsNewProjectVisible = true;
    }

    [RelayCommand]
    public void CancelNewProject() => IsNewProjectVisible = false;

    [RelayCommand(CanExecute = nameof(CanCreateProject))]
    public async Task CreateProject()
    {
        // The box can change while plugins are asked, so what was typed is taken now.
        var typed = NewProjectName;
        var veto = await plugins.ProjectCreatingAsync(new ProjectCreatingArgs(typed.Trim()));
        var result = veto is null ? projectService.CreateProject(typed) : OperationResult.Refused(veto.Message);
        if (!result.Succeeded)
        {
            NewProjectError = result.Reason;
            return;
        }

        IsNewProjectVisible = false;
        ClearSearch();
        Scan();

        var folderName = ProjectNaming.Normalize(typed.Trim());
        if (Projects.FirstOrDefault(x => x.FolderName.Equals(folderName, StringComparison.OrdinalIgnoreCase)) is { } created)
            plugins.ProjectCreated(new ProjectArgs(created.Name, created.Path));
    }

    private bool CanCreateProject() => IsUsable(NewProjectName);

    #endregion

    #region Rename review

    [ObservableProperty]
    private bool isReviewVisible;

    /// <summary>The folder's current name.</summary>
    [ObservableProperty]
    private string reviewFolderName = string.Empty;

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

    private void ShowNextReview()
    {
        if (!_reviewQueue.TryDequeue(out var next))
        {
            _reviewing = null;
            IsReviewVisible = false;
            return;
        }

        _reviewing = next;
        _reviewIndex++;
        ReviewFolderName = next.FolderName;
        ReviewNewName = ProjectNaming.Normalize(next.FolderName);
        ReviewError = null;
        ReviewProgress = _reviewTotal > 1 ? $"{_reviewIndex} of {_reviewTotal}" : string.Empty;
        IsReviewVisible = true;
    }

    /// <summary>Renames the folder as suggested (or as edited), and gives it its settings file.</summary>
    [RelayCommand(CanExecute = nameof(CanRenameReviewed))]
    public void RenameReviewed() => FinishReview(ReviewNewName);

    /// <summary>Gives the folder its settings file and leaves its name alone.</summary>
    [RelayCommand]
    public void KeepReviewedName() => FinishReview(null);

    /// <summary>Decides nothing: the folder is offered again on the next launch, or when the list is refreshed.</summary>
    [RelayCommand]
    public void SkipReviewed()
    {
        if (_reviewing is not null)
            _skipped.Add(_reviewing.Path);

        ShowNextReview();
    }

    private bool CanRenameReviewed() => IsUsable(ReviewNewName);

    private void FinishReview(string? newFolderName)
    {
        if (_reviewing is null)
            return;

        var result = projectService.AdoptProject(_reviewing, newFolderName);
        if (!result.Succeeded)
        {
            ReviewError = result.Reason;
            return;
        }

        // The list changes under the dialog as each folder is renamed, so refresh it before the next one.
        ShowProjects(projectService.GetProjects());
        ShowNextReview();
    }

    #endregion

    private static bool IsUsable(string name) =>
        ProjectNaming.GetProjectProblem(ProjectNaming.Normalize(name)) is null;

    private static string DescribeFolder(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "The folder name will appear here";

        var normalized = ProjectNaming.Normalize(name);
        return ProjectNaming.GetProjectProblem(normalized) ?? normalized;
    }
}
