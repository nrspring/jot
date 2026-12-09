using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Jot.App.Sections.Project;

/// <summary>A file offered on the page shown while none is open.</summary>
/// <param name="RelativePath">Where it is, relative to the project folder.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Where">The folders it is in, in the names the user gave them. Empty for a file at the top of the project.</param>
/// <param name="IsStarred">True for a starred file, which is shown with its star.</param>
public sealed record StartItem(string RelativePath, string Title, string Where, bool IsStarred)
{
    public bool HasWhere => Where.Length > 0;
}

public partial class ProjectViewModel
{
    private const int StarredShown = 8;
    private const int RecentShown = 6;

    /// <summary>The project's starred files, for the page shown while no file is open.</summary>
    public ObservableCollection<StartItem> StarredStart { get; } = [];

    /// <summary>The project's files opened most recently, apart from the starred ones, for the same page.</summary>
    public ObservableCollection<StartItem> RecentStart { get; } = [];

    [ObservableProperty]
    private bool hasStarredStart;

    [ObservableProperty]
    private bool hasRecentStart;

    /// <summary>Reads what to offer again: the starred files, then those opened lately that aren't starred.</summary>
    private void RefreshStart()
    {
        var starred = content.StarredFiles(Project.Path).Take(StarredShown)
            .Select(x => new StartItem(x.RelativePath, x.DisplayName, FoldersOf(x.RelativePath), true))
            .ToList();

        var listed = starred.Select(x => x.RelativePath.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recent = recentNotes.Latest(RecentShown + starred.Count, Project.Path)
            .Where(x => !listed.Contains(x.RelativePath.Replace('\\', '/')))
            .Take(RecentShown)
            .Select(x => new StartItem(x.RelativePath, x.Title, FoldersOf(x.RelativePath), false))
            .ToList();

        Fill(StarredStart, starred);
        Fill(RecentStart, recent);
        HasStarredStart = StarredStart.Count > 0;
        HasRecentStart = RecentStart.Count > 0;
    }

    private static void Fill(ObservableCollection<StartItem> list, List<StartItem> items)
    {
        list.Clear();
        foreach (var item in items)
            list.Add(item);
    }

    /// <summary>The folders a file is in, named as the tree names them, which is as the user did. Empty at the top of the project.</summary>
    private string FoldersOf(string relativePath)
    {
        var steps = new List<string>();
        var path = string.Empty;
        foreach (var segment in (Path.GetDirectoryName(relativePath) ?? string.Empty).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? segment : Path.Combine(path, segment);
            steps.Add(FindNode(path, expand: false)?.Name ?? segment);
        }

        return string.Join(" › ", steps);
    }

    /// <summary>A file on the page shown while none is open: opens it.</summary>
    [RelayCommand]
    public void OpenStartItem(StartItem item) => OpenFoundFile(item.RelativePath);
}
