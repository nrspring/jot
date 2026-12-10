using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.App.Support.Constants;
using Jot.App.Support.Styles;
using Jot.Services.Projects.Models;
using Jot.Services.Search;

namespace Jot.App.Sections.Home;

/// <summary>One line of the search's results: a project, or a file in one.</summary>
public sealed class SearchRow(SearchHit hit)
{
    public ProjectInfo Project => hit.Project;

    /// <summary>Null when the row is a project.</summary>
    public string? RelativePath => hit.RelativePath;

    public Geometry Icon => hit.RelativePath is null ? JotIcons.Folder : JotIcons.File;

    public IReadOnlyList<MatchRun> Title => hit.Title;

    /// <summary>The project and folders the file is in.</summary>
    public string Where => hit.RelativePath is null ? "Project" : string.Join(" › ", [hit.Project.Name, .. hit.Folder]);

    public IReadOnlyList<MatchRun> Snippet => hit.Snippet;

    public bool HasSnippet => hit.Snippet.Count > 0;
}

/// <summary>A file opened lately, offered on the list of projects.</summary>
public sealed record RecentRow(ProjectInfo Project, string RelativePath, string Title, DateTime OpenedAt)
{
    public string ProjectName => Project.Name;
}

/// <summary>A result the user chose to open.</summary>
/// <param name="Words">What was searched for, to be shown where it is in the file.</param>
public sealed record SearchOpenRequest(ProjectInfo Project, string? RelativePath, IReadOnlyList<string> Words);

public partial class HomeViewModel
{
    /// <summary>How long typing has to stop before the files are read.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(250);

    private CancellationTokenSource? _search;

    /// <summary>What searching has read from files. Typing one more letter then reads nothing again; it is let go when the box is emptied.</summary>
    private readonly SearchTextCache _searchCache = new();

    [ObservableProperty]
    private string searchText = string.Empty;

    /// <summary>True while there is something to search for, when the results take the cards' place.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCards))]
    [NotifyPropertyChangedFor(nameof(ShowsRecent))]
    private bool isSearching;

    public bool ShowsCards => !IsSearching && !HasNoProjects;

    public ObservableCollection<SearchRow> Results { get; } = [];

    [ObservableProperty]
    private int selectedResult = -1;

    /// <summary>How the search is going, or went.</summary>
    [ObservableProperty]
    private string searchStatus = string.Empty;

    /// <summary>The result opened last, which is the one selected on coming back.</summary>
    public SearchRow? LastOpened { get; private set; }

    /// <summary>Asks for the cursor to be put in the search box.</summary>
    public event EventHandler? SearchFocusRequested;

    public void FocusSearch() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    partial void OnSearchTextChanged(string value) => _ = SearchAsync(SearchDelay);

    [RelayCommand]
    public void ClearSearch() => SearchText = string.Empty;

    /// <summary>Searches for what is in the box, in place of any search still going.</summary>
    private async Task SearchAsync(TimeSpan delay)
    {
        _search?.Cancel();
        var search = _search = new CancellationTokenSource();
        var cancel = search.Token;
        var query = SearchText;

        if (ProjectSearch.Terms(query).Count == 0)
        {
            Results.Clear();
            SearchStatus = string.Empty;
            IsSearching = false;
            _searchCache.Clear();
            return;
        }

        IsSearching = true;
        SearchStatus = "Searching…";
        try
        {
            await Task.Delay(delay, cancel);

            Results.Clear();
            var projects = Projects.ToList();

            // Results are shown as they turn up. Those of a search that has been replaced are dropped.
            var summary = await Task.Run(() => new ProjectSearch(content, _searchCache, path => pluginCatalog.IsTextFormat(Path.GetDirectoryName(path) ?? string.Empty, Path.GetExtension(path))).Run(projects, query,
                hit => Dispatcher.UIThread.Post(() =>
                {
                    if (cancel.IsCancellationRequested)
                        return;

                    Results.Add(new SearchRow(hit));
                    if (Results.Count == 1)
                        SelectedResult = 0;
                }), cancel), cancel);

            if (!cancel.IsCancellationRequested)
                SearchStatus = Describe(summary);
        }
        catch (OperationCanceledException)
        {
            // More was typed, or the box was cleared.
        }
        catch (Exception ex)
        {
            // Nothing a search meets may bring Jot down.
            SearchStatus = $"Jot couldn't finish the search: {ex.Message}";
        }
    }

    private static string Describe(SearchSummary summary)
    {
        var found = summary.Stopped ? $"Showing the first {summary.Found} matches. Type more to narrow them."
            : summary.Found == 0 ? "No matches."
            : summary.Found == 1 ? "1 match"
            : $"{summary.Found} matches";

        return summary.OnlineOnly == 0 ? found
            : $"{found.TrimEnd('.')} · {summary.OnlineOnly} online-only {(summary.OnlineOnly == 1 ? "file was" : "files were")} searched by name only";
    }

    /// <summary>Opens a result in a tab of its own, so the results stay here.</summary>
    public async Task OpenResultAsync(SearchRow row)
    {
        // The project may have been renamed, or gone, since it was found.
        var project = Projects.FirstOrDefault(x => x.Path.Equals(row.Project.Path, StringComparison.OrdinalIgnoreCase));
        if (project is null || !Directory.Exists(project.Path))
        {
            Scan();
            await SearchAsync(TimeSpan.Zero);
            return;
        }

        LastOpened = row;
        await MainWindow.SendMessage(this, AppMessageConstants.OPEN_SEARCH_RESULT, new SearchOpenRequest(project, row.RelativePath, ProjectSearch.Terms(SearchText)));
    }
}
