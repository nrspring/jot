using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.ViewModels;
using Jot.App.Sections.Home;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Project;

/// <summary>
/// One tab: an open project, or a new tab showing the list of projects to choose from. Its page and view are kept while
/// the tab is open, so switching tabs loses nothing.
/// </summary>
public partial class ProjectTab(PageViewModel page, Control view) : ObservableObject
{
    public PageViewModel Page { get; } = page;

    public Control View { get; } = view;

    /// <summary>The open project's page, or null while the tab is still choosing one.</summary>
    public ProjectViewModel? Project => Page as ProjectViewModel;

    /// <summary>What the tab is called.</summary>
    [ObservableProperty]
    private string title = string.Empty;

    public string Tip => Project?.FolderPath ?? "Choose a project";

    /// <summary>False for a new tab that is the only one: closing it would just bring up another.</summary>
    [ObservableProperty]
    private bool canClose = true;

    /// <summary>True for the active tab, which receives window-level tab shortcuts.</summary>
    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private bool isOnRight;

    /// <summary>True while the tab is being dragged to another place in the strip.</summary>
    [ObservableProperty]
    private bool isDragging;
}

/// <summary>The main page: a strip of tabs, with one or two of their pages visible below.</summary>
/// <param name="createProjectTab">Builds a tab for a project. The flag says whether to look for folders added outside Jot.</param>
/// <param name="createChooserTab">Builds a tab showing the list of projects.</param>
public partial class ProjectTabsViewModel(
    ISendMessage mainWindow,
    Func<ProjectInfo, bool, ProjectTab> createProjectTab,
    Func<ProjectTab> createChooserTab,
    IPluginDispatcher plugins,
    PluginUi pluginUi,
    ISettingsService settings) : PageViewModel(mainWindow)
{
    public ObservableCollection<ProjectTab> Tabs { get; } = [];

    /// <summary>The active tab. Null only while one is taking another's place.</summary>
    [ObservableProperty]
    private ProjectTab? selected;

    private (ProjectTab? Left, ProjectTab? Right) _panes;

    public (ProjectTab? Left, ProjectTab? Right) Panes => _panes;

    public bool IsSplit => Panes.Right is not null;

    /// <summary>Opens another tab on a project with one of its files showing. It goes next to the tab it was asked from.</summary>
    public async Task OpenInNewTabAsync(ProjectViewModel source, string relativePath)
    {
        // The new tab reads the file from disk, so what is unsaved here is written first.
        if (!await source.CanNavigateAwayAsync())
            return;

        var from = Tabs.FirstOrDefault(x => x.Page == source);
        if (from is null)
            return;

        // Folders added outside Jot were asked about when the project was opened.
        var tab = await BuildAsync(source.Project, lookForNewFolders: false);
        Add(tab, Tabs.IndexOf(from) + 1);
        tab.Project!.OpenProjectFile(Path.GetFullPath(Path.Combine(source.Project.Path, relativePath)));
    }

    /// <summary>
    /// Deletes files and folders of a project. Any tab on it may have what is going open, so each one holds off saving
    /// while it is deleted, and closes it afterwards rather than writing it back.
    /// </summary>
    public async Task DeleteAsync(ProjectViewModel source, IReadOnlyList<string> relativePaths)
    {
        var pages = TabsOf(source.Project.Path).Select(x => x.Project!).ToList();
        var held = new List<ProjectViewModel>();
        try
        {
            foreach (var page in pages)
            {
                if (await page.HoldSavingAsync(relativePaths))
                    held.Add(page);
            }

            source.Delete(relativePaths);
        }
        finally
        {
            foreach (var page in pages)
                page.FinishDelete(relativePaths, held.Contains(page));
        }
    }

    /// <summary>
    /// Renames a folder of a project. Any tab on it may have a file in the folder open, so each one holds off saving
    /// while it is renamed, and follows it to the new path afterwards.
    /// </summary>
    public async Task RenameFolderAsync(ProjectViewModel source, string relativePath, string newName)
    {
        if (!await source.MayRenameFolderAsync(relativePath, newName))
            return;

        var pages = TabsOf(source.Project.Path).Select(x => x.Project!).ToList();
        var held = new List<ProjectViewModel>();
        string? newPath = null;
        try
        {
            foreach (var page in pages)
            {
                // A rename can change links in any note of the project, so what is typed anywhere is saved first.
                await page.CanNavigateAwayAsync();
                if (await page.HoldSavingAsync([relativePath]))
                    held.Add(page);
            }

            newPath = source.RenameFolder(relativePath, newName);
        }
        finally
        {
            foreach (var page in pages)
                page.FinishFolderRename(relativePath, newPath, held.Contains(page));
        }
    }

    /// <summary>
    /// Renames a file of a project. Any tab on it may have the file open, and a rename can change links in any note, so each
    /// one holds off saving while it is renamed, and follows the file to its new name afterwards.
    /// </summary>
    public async Task RenameFileAsync(ProjectViewModel source, string relativePath, string newName)
    {
        if (!await source.MayRenameFileAsync(relativePath, newName))
            return;

        var pages = TabsOf(source.Project.Path).Select(x => x.Project!).ToList();
        var held = new List<ProjectViewModel>();
        string? newPath = null;
        try
        {
            foreach (var page in pages)
            {
                await page.CanNavigateAwayAsync();
                if (await page.HoldSavingAsync([relativePath]))
                    held.Add(page);
            }

            newPath = source.RenameFile(relativePath, newName);
        }
        finally
        {
            foreach (var page in pages)
                page.FinishFolderRename(relativePath, newPath, held.Contains(page));
        }
    }

    /// <summary>Files were moved in one tab: any other tab on the project follows them to where they are now.</summary>
    public void FollowMoves(ProjectViewModel source, IReadOnlyList<MovedItem> moved)
    {
        foreach (var page in TabsOf(source.Project.Path).Select(x => x.Project!).Where(x => x != source).ToList())
            page.FollowMoves(moved);
    }

    /// <summary>Brings up a tab showing the projects when there are none at all.</summary>
    public Task EnsureATabAsync() => Tabs.Count == 0 ? NewTab() : Task.CompletedTask;

    /// <summary>The tabs as they are now, and which is showing, to be reopened next time.</summary>
    public (List<TabState> Tabs, int Selected, SplitState? Split) Capture() =>
        (Tabs.Select(x => x.Project?.CaptureState() ?? new TabState(null)).ToList(),
            Selected is null ? 0 : Math.Max(0, Tabs.IndexOf(Selected)),
            Panes is ({ } left, { } right) ? new SplitState(Tabs.IndexOf(left), Tabs.IndexOf(right)) : null);

    /// <summary>Reopens last time's tabs. One whose project has gone is left out.</summary>
    public async Task RestoreAsync(IReadOnlyList<TabState> saved, int selected, IReadOnlyList<ProjectInfo> projects, SplitState? split = null)
    {
        ProjectTab? show = null;
        ProjectTab? left = null;
        ProjectTab? right = null;
        for (var i = 0; i < saved.Count; i++)
        {
            var state = saved[i];
            ProjectTab tab;
            if (state.Project is null)
            {
                tab = createChooserTab();
                await tab.Page.Initialize();
                Tabs.Add(tab);
                Attach(tab, firstOfProject: false);
            }
            else if (projects.FirstOrDefault(x => IsSame(x.FolderName, state.Project)) is { } project)
            {
                var first = !TabsOf(project.Path).Any();
                tab = await BuildAsync(project, lookForNewFolders: first);
                Tabs.Add(tab);
                Attach(tab, first);
                tab.Project!.RestoreState(state);
            }
            else
                continue;

            if (i == split?.Left)
                left = tab;
            if (i == split?.Right)
                right = tab;

            // The one that was showing, or failing that the nearest one before it.
            if (show is null || i <= selected)
                show = tab;
        }

        if (left is not null && right is not null && left != right && (show == left || show == right))
            SetPanes(left, right);

        if (show is not null)
            Select(show);
    }

    /// <summary>The button after the tabs: a tab showing the projects.</summary>
    [RelayCommand]
    public async Task NewTab()
    {
        var tab = createChooserTab();
        await tab.Page.Initialize();
        Add(tab, Tabs.Count);
    }

    /// <summary>Puts the cursor in a search box: this tab's if it is a list of projects, otherwise a new tab's.</summary>
    public async Task SearchAsync()
    {
        if (Selected?.Page is not HomeViewModel)
            await NewTab();

        (Selected?.Page as HomeViewModel)?.FocusSearch();
    }

    /// <summary>
    /// Opens what a search found in a tab of its own, next to the search, which stays as it is. A tab already showing
    /// that file, or for a project any tab on it, is switched to instead. A file is shown where <paramref name="words"/> are.
    /// </summary>
    public async Task OpenBesideAsync(ProjectTab chooser, ProjectInfo project, string? relativePath, IReadOnlyList<string> words)
    {
        var open = TabsOf(project.Path).FirstOrDefault(x => relativePath is null
            || (x.Project!.DocumentPath is { } shown && IsSame(shown, relativePath)));
        if (open is not null)
        {
            Select(open);
            if (relativePath is not null && words.Count > 0)
                open.Project!.ShowWords(relativePath, words);

            return;
        }

        var tab = await BuildAsync(project, lookForNewFolders: !TabsOf(project.Path).Any());
        var index = Tabs.IndexOf(chooser);
        if (index < 0)
            return;

        Add(tab, index + 1);
        if (relativePath is not null)
        {
            tab.Project!.OpenFoundFile(relativePath);
            if (words.Count > 0)
                tab.Project!.ShowWords(relativePath, words);
        }
        else
            tab.Project!.OpenFirstFile();
    }

    /// <summary>The new tab whose list of projects <paramref name="page"/> is, or null when it is some other page.</summary>
    public ProjectTab? ChooserTab(object page) => Tabs.FirstOrDefault(x => x.Page == page && x.Page is HomeViewModel);

    /// <summary>Opens the project chosen in a new tab, in that tab.</summary>
    public async Task ChooseAsync(ProjectTab chooser, ProjectInfo project)
    {
        var tab = await BuildAsync(project, lookForNewFolders: true);
        var index = Tabs.IndexOf(chooser);
        if (index < 0)
            return;

        var first = !TabsOf(project.Path).Any();
        var wasSelected = chooser == Selected;
        if (wasSelected)
        {
            Selected = null;
            chooser.IsSelected = false;
        }

        Tabs[index] = tab;
        Attach(tab, first);
        if (chooser == Panes.Right)
            SetPanes(Panes.Left, tab);
        else if (chooser == Panes.Left)
            SetPanes(tab, Panes.Right);

        if (wasSelected)
            Select(tab);
    }

    public bool CanShowOnRight(ProjectTab tab) => tab != Panes.Left && tab != Panes.Right && Tabs.Contains(tab);

    public void ShowOnRight(ProjectTab tab)
    {
        if (Panes.Left is { } left && CanShowOnRight(tab))
            ShowSideBySide(left, tab);
    }

    public void ShowSideBySide(ProjectTab left, ProjectTab right)
    {
        if (left == right || !Tabs.Contains(left) || !Tabs.Contains(right))
            return;

        var (oldLeft, oldRight) = Panes;
        SetPanes(left, right);
        SaveHidden(oldLeft);
        SaveHidden(oldRight);
        Select(right);

        void SaveHidden(ProjectTab? tab)
        {
            // Select saves the previously active tab. Save any other pane being replaced too.
            if (tab is not null && tab != left && tab != right && tab != Selected)
                _ = tab.Page.CanNavigateAwayAsync();
        }
    }

    [RelayCommand]
    private void ExitSplit()
    {
        if (!IsSplit || Selected is not { } keep)
            return;

        var hide = keep == Panes.Left ? Panes.Right : Panes.Left;
        SetPanes(keep, null);
        if (hide is not null)
            _ = hide.Page.CanNavigateAwayAsync();
    }

    private void SetPanes(ProjectTab? left, ProjectTab? right)
    {
        if (_panes == (left, right))
            return;

        var wasSplit = IsSplit;
        if (right != _panes.Right)
        {
            if (_panes.Right is { } previousRight)
                previousRight.IsOnRight = false;
            if (right is not null)
                right.IsOnRight = true;
        }

        _panes = (left, right);
        OnPropertyChanged(nameof(Panes));
        if (wasSplit != IsSplit)
            OnPropertyChanged(nameof(IsSplit));
    }

    /// <summary>Shows a tab. The one being left is saved.</summary>
    [RelayCommand]
    public void Select(ProjectTab tab)
    {
        if (tab == Selected || !Tabs.Contains(tab))
            return;

        var alreadyVisible = IsSplit && (tab == Panes.Left || tab == Panes.Right);
        var previous = Selected;
        if (previous is not null)
            previous.IsSelected = false;

        Selected = tab;
        tab.IsSelected = true;
        if (tab != Panes.Right)
            SetPanes(tab, Panes.Right);

        _ = SaveThenLookAgainAsync(previous, tab, alreadyVisible);
    }

    /// <summary>Shows the tab <paramref name="step"/> places along, going round from the last to the first and back.</summary>
    public void SelectNeighbour(int step)
    {
        if (Tabs.Count < 2 || Selected is null)
            return;

        var index = Tabs.IndexOf(Selected);
        if (index < 0)
            return;

        Select(Tabs[((index + step) % Tabs.Count + Tabs.Count) % Tabs.Count]);
    }

    /// <summary>
    /// Saves the tab that was left, then brings the one now showing up to date. In that order, because both can be on the
    /// same project, or the same file.
    /// </summary>
    private async Task SaveThenLookAgainAsync(ProjectTab? previous, ProjectTab tab, bool alreadyVisible)
    {
        // If it can't be saved the edits stay in its tab, with the reason, and leaving the page or closing asks again.
        if (previous is not null)
            await previous.Page.CanNavigateAwayAsync();

        if (tab != Selected)
            return;

        if (tab.Page is HomeViewModel chooser && !alreadyVisible)
            chooser.Reload();
        else if (tab.Project is { } page)
        {
            // A hidden tab may have missed file-list updates. Leave a visible list in place under the pointer.
            if (!alreadyVisible && TabsOf(page.Project.Path).Count() > 1)
                page.RefreshAfterOutsideChange();
            else
                page.ReloadIfChangedOnDisk();
        }
    }

    /// <summary>Closes a tab, saving it first. A tab that can't be saved stays open and is shown, to say why.</summary>
    [RelayCommand]
    public async Task Close(ProjectTab tab)
    {
        if (!await tab.Page.CanNavigateAwayAsync())
        {
            Select(tab);
            return;
        }

        var index = Tabs.IndexOf(tab);
        if (index < 0)
            return;

        var wasSelected = tab == Selected;
        if (wasSelected)
            Selected = null;

        Remove(tab);

        // Keep the other pane visible, or show the nearest tab in the strip. With none left, open a new one.
        if (Tabs.Count == 0)
            await NewTab();
        else if (wasSelected)
            Select(Panes.Left ?? Tabs[Math.Min(index, Tabs.Count - 1)]);
    }

    /// <summary>Puts a tab at another place in the strip, as when it is dragged. The tab showing stays the one showing.</summary>
    public void Move(ProjectTab tab, int index)
    {
        var from = Tabs.IndexOf(tab);
        if (from < 0)
            return;

        index = Math.Clamp(index, 0, Tabs.Count - 1);
        if (index != from)
            Tabs.Move(from, index);
    }

    /// <summary>True when the tab has another to its right, so there is something for "close tabs to the right" to close.</summary>
    public bool HasTabsToRight(ProjectTab tab)
    {
        var index = Tabs.IndexOf(tab);
        return index >= 0 && index < Tabs.Count - 1;
    }

    /// <summary>Closes every tab to the right of this one. The tab itself stays, and is shown if the one showing was closed.</summary>
    public async Task CloseToRightAsync(ProjectTab tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index >= 0)
            await CloseManyAsync(Tabs.Skip(index + 1).ToList(), keep: tab);
    }

    /// <summary>Closes every tab but this one, which is then the one shown.</summary>
    public async Task CloseOthersAsync(ProjectTab tab)
    {
        if (Tabs.Contains(tab))
            await CloseManyAsync(Tabs.Where(x => x != tab).ToList(), keep: tab);
    }

    /// <summary>Closes every tab, leaving one new one.</summary>
    public Task CloseAllTabsAsync() => CloseManyAsync(Tabs.ToList(), keep: null);

    /// <summary>
    /// Closes several tabs, saving each first. If any can't be saved none is closed: that tab is shown, to say why, and
    /// what is typed in it is not lost.
    /// </summary>
    /// <param name="keep">The tab to show if the one showing is among those closed. Null shows the last that is left, or a new tab if none is.</param>
    private async Task CloseManyAsync(IReadOnlyList<ProjectTab> closing, ProjectTab? keep)
    {
        if (closing.Count == 0)
            return;

        foreach (var tab in closing)
        {
            if (await tab.Page.CanNavigateAwayAsync())
                continue;

            Select(tab);
            return;
        }

        var showingGoes = Selected is not null && closing.Contains(Selected);
        if (showingGoes)
            Selected = null;

        foreach (var tab in closing)
            Remove(tab);

        if (Tabs.Count == 0)
            await NewTab();
        else if (showingGoes)
            Select(Panes.Left ?? keep ?? Tabs[^1]);
    }

    /// <summary>
    /// Closes every tab without saving, leaving one new one, for when the notes folder has changed. The tabs were saved
    /// when the page was left.
    /// </summary>
    public Task CloseAll()
    {
        Selected = null;
        SetPanes(null, null);
        foreach (var tab in Tabs.ToList())
            Remove(tab);

        return NewTab();
    }

    /// <summary>A project was renamed in one tab: any other tab on it takes the new name too.</summary>
    public void FollowRename(ProjectInfo renamed)
    {
        foreach (var tab in TabsOf(renamed.Path).ToList())
            tab.Project!.FollowRename(renamed.Name);
    }

    /// <summary>Tells the plugins every open project is closing, because Jot is.</summary>
    public void AnnounceAllClosed()
    {
        foreach (var page in Tabs.Select(x => x.Project).OfType<ProjectViewModel>().DistinctBy(x => x.Project.Path, StringComparer.OrdinalIgnoreCase))
            plugins.ProjectClosed(ArgsFor(page));
    }

    /// <summary>Saves every tab before the page is left. The first that can't be saved is shown, and the page is stayed on.</summary>
    public override async Task<bool> CanNavigateAwayAsync()
    {
        foreach (var tab in Tabs.ToList())
        {
            if (await tab.Page.CanNavigateAwayAsync())
                continue;

            Select(tab);
            return false;
        }

        return true;
    }

    private async Task<ProjectTab> BuildAsync(ProjectInfo project, bool lookForNewFolders)
    {
        var tab = createProjectTab(project, lookForNewFolders);
        await tab.Page.Initialize();
        return tab;
    }

    private void Add(ProjectTab tab, int index)
    {
        var first = tab.Project is { } page && !TabsOf(page.Project.Path).Any();
        Tabs.Insert(index, tab);
        Attach(tab, first);
        Select(tab);
    }

    /// <summary>Starts following a tab that has been put in the strip.</summary>
    /// <param name="firstOfProject">True when its project had no other tab, which is when the project counts as opened.</param>
    private void Attach(ProjectTab tab, bool firstOfProject)
    {
        // A list of projects is renamed after what is searched for in it.
        if (tab.Page is HomeViewModel chooser)
            chooser.PropertyChanged += OnPagePropertyChanged;

        if (tab.Project is { } page)
        {
            StartWatching();
            pluginUi.Attach(page);
            page.PropertyChanged += OnPagePropertyChanged;
            if (firstOfProject)
                plugins.ProjectOpened(ArgsFor(page));
        }

        UpdateTitles();
    }

    private void Remove(ProjectTab tab)
    {
        if (tab == Panes.Left)
            SetPanes(Panes.Right, null);
        else if (tab == Panes.Right)
            SetPanes(Panes.Left, null);

        Tabs.Remove(tab);
        tab.IsSelected = false;
        if (tab.Page is HomeViewModel chooser)
            chooser.PropertyChanged -= OnPagePropertyChanged;

        if (tab.Project is { } page)
        {
            pluginUi.Detach(page);
            page.PropertyChanged -= OnPagePropertyChanged;
            if (!TabsOf(page.Project.Path).Any())
                plugins.ProjectClosed(ArgsFor(page));
        }

        UpdateTitles();
    }

    #region Watching for changes made by other programs

    /// <summary>How long between looks: a setting, read each time so that a change to it applies without a restart.</summary>
    private TimeSpan LookEvery => settings.OutsideChangeCheckEvery;

    /// <summary>The most a slow disk can stretch the wait to: a minute, or what the setting asks for if that is longer.</summary>
    private TimeSpan LookAtLeastEvery => LookEvery > TimeSpan.FromMinutes(1) ? LookEvery : TimeSpan.FromMinutes(1);

    private DispatcherTimer? _watch;

    private void StartWatching()
    {
        if (_watch is not null)
            return;

        _watch = new DispatcherTimer { Interval = LookEvery };
        _watch.Tick += async (_, _) => await LookForOutsideChangesAsync();
        _watch.Start();
    }

    /// <summary>Brings every open project's list up to date. The clock is stopped meanwhile, so looks don't pile up.</summary>
    private async Task LookForOutsideChangesAsync()
    {
        _watch!.Stop();
        var took = Stopwatch.StartNew();
        try
        {
            foreach (var page in Tabs.Select(x => x.Project).OfType<ProjectViewModel>().ToList())
                await page.CheckForOutsideChangesAsync();
        }
        catch (Exception ex)
        {
            // Looking is a convenience, which must never bring Jot down. The refresh button still says what is wrong.
            Debug.WriteLine(ex);
        }
        finally
        {
            // Where looking is slow, as on a very large project or a network drive, it is done less often.
            var wait = took.Elapsed * 20;
            var every = LookEvery;
            var most = LookAtLeastEvery;
            _watch.Interval = wait < every ? every : wait > most ? most : wait;
            _watch.Start();
        }
    }

    #endregion

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProjectViewModel.Name) or nameof(ProjectViewModel.DocumentTitle) or nameof(ProjectViewModel.DocumentPath)
            or nameof(HomeViewModel.SearchText) or nameof(HomeViewModel.IsSearching))
            UpdateTitles();
    }

    /// <summary>
    /// A tab is called by its project's name, with the open file's when that project has more than one tab. A list of
    /// projects is a new tab, until something is searched for.
    /// </summary>
    private void UpdateTitles()
    {
        foreach (var tab in Tabs)
        {
            tab.CanClose = Tabs.Count > 1 || tab.Project is not null;
            if (tab.Project is not { } page)
                tab.Title = tab.Page is HomeViewModel { IsSearching: true } search ? $"Search: {search.SearchText.Trim()}" : "New tab";
            else if (page.HasDocument && TabsOf(page.Project.Path).Count() > 1)
                tab.Title = $"{page.Name} · {page.DocumentTitle}";
            else
                tab.Title = page.Name;
        }
    }

    private IEnumerable<ProjectTab> TabsOf(string projectPath) =>
        Tabs.Where(x => x.Project is { } page && IsSame(page.Project.Path, projectPath));

    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static ProjectArgs ArgsFor(ProjectViewModel page) => new(page.Project.Name, page.Project.Path);
}
