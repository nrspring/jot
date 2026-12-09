using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Services.Projects;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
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
}
