using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.Models;
using Jot.Mvvm.Support.Constants;
using Jot.Mvvm.ViewModels;
using Jot.App.Sections.Administration;
using Jot.App.Sections.Home;
using Jot.App.Sections.PluginApproval;
using Jot.App.Sections.Project;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;
using System.Runtime.InteropServices;

namespace Jot.App.MainWindow;

public partial class MainWindowViewModel(
    IPageFactory pageFactory,
    ISettingsService settingsService,
    IFolderPickerService folderPickerService,
    IAppConfig appConfig,
    IPluginCatalog pluginCatalog,
    IPluginDispatcher plugins,
    IPluginApprovals approvals,
    IPluginApprovalPrompt approvalPrompt,
    IPluginRemovals pluginRemovals,
    IAppRestarter restarter,
    IUserNotices notices,
    IAppLog log,
    ISessionStore sessionStore,
    IProjectService projectService,
    PictureCleanupSchedule pictureCleanup,
    PluginStatusViewModel pluginStatus) : SpinningViewModelBase, ISendMessage
{
    private readonly IPageFactory _pageFactory = pageFactory;

    [ObservableProperty]
    private PageViewModel? currentViewModel;

    [ObservableProperty]
    private Control? currentView;

    /// <summary>True while Administration is showing instead of the tabs.</summary>
    [ObservableProperty]
    private bool isAdministrationOpen;

    /// <summary>The page of tabs, which is what Jot opens to.</summary>
    private ProjectTabsViewModel? _projectTabs;

    /// <summary>Shown in the footer.</summary>
    public string Version => VersionInfo.VERSION;

    /// <summary>What the footer says about plugins.</summary>
    public PluginStatusViewModel PluginStatus { get; } = pluginStatus;

    /// <summary>True while Jot is asking where to keep the notes. Nothing else works until that is answered.</summary>
    [ObservableProperty]
    private bool isNotesRootPromptVisible;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseNotesRootCommand))]
    private string notesRootPath = string.Empty;

    [ObservableProperty]
    private string? notesRootError;

    [ObservableProperty]
    private string notesRootPromptMessage = string.Empty;

    public string SuggestedNotesRoot => appConfig.SuggestedNotesRoot;

    public async Task Initialize()
    {
        settingsService.Load();
        LogStarted();

        if (!settingsService.HasUsableNotesRoot)
        {
            // Either a first run, or the folder chosen last time has gone (renamed, deleted, drive missing).
            var previous = settingsService.NotesRoot;
            if (!string.IsNullOrWhiteSpace(previous))
                log.Warning($"The notes folder can't be found: {previous}");
            else
                log.Info("No notes folder is set yet. Asking for one.");
            NotesRootPromptMessage = string.IsNullOrWhiteSpace(previous)
                ? "Jot keeps your notes in a folder on this computer. Each project is a subfolder of it. Choose where that folder should be."
                : $"Jot can't find your notes folder:\n{previous}\nChoose it again, or pick a new place.";
            NotesRootPath = string.IsNullOrWhiteSpace(previous) ? appConfig.SuggestedNotesRoot : previous;
            NotesRootError = null;
            IsNotesRootPromptVisible = true;
            return;
        }

        IsNotesRootPromptVisible = false;
        IsSpinning = true;
        try
        {
            await StartPluginsAsync();
            await _pageFactory.PopulatePageViewModelFactories(this);
            _projectTabs = (ProjectTabsViewModel)(await _pageFactory.GetPage(this, SectionConstants.PROJECT)).PageViewModel;
            await LoadPage(SectionConstants.PROJECT);
            AnnounceStarted();

            // After the plugins hear Jot has started, so they hear about the projects and notes reopened here.
            await RestoreSessionAsync();

            // Unused pictures are tidied away from here on. What is open counts as using them, saved or not.
            pictureCleanup.Start(OpenTexts);
        }
        finally
        {
            IsSpinning = false;
        }
    }

    private IReadOnlyList<string> OpenTexts() =>
        _projectTabs?.Tabs.Select(x => x.Project).OfType<ProjectViewModel>().Where(x => x.DocumentPath is not null).Select(x => x.DocumentText).ToList() ?? [];

    #region Last time's tabs

    /// <summary>True once last time's tabs are back, or there were none. Until then there is nothing worth saving.</summary>
    private bool _sessionRestored;

    private async Task RestoreSessionAsync()
    {
        if (_projectTabs is null)
            return;

        IsSpinning = true;
        try
        {
            var session = sessionStore.Load();
            NoteZoom.Level = session?.Zoom ?? 1;
            if (session is { Tabs: { Count: > 0 } tabs } && IsNotesRoot(session.NotesRoot))
                await _projectTabs.RestoreAsync(tabs, session.Selected, projectService.GetProjects(), session.Split);
        }
        catch (Exception ex)
        {
            // Whatever went wrong, Jot still has to open.
            log.Error("Jot couldn't reopen the tabs from last time.", ex);
        }

        await _projectTabs.EnsureATabAsync();
        _sessionRestored = true;
    }

    private bool IsNotesRoot(string? path) => string.Equals(path, settingsService.NotesRoot, StringComparison.OrdinalIgnoreCase);

    /// <summary>Remembers the tabs and the window for next time. Called as the window closes.</summary>
    public void SaveSession(WindowPlacement window)
    {
        if (!_sessionRestored || _projectTabs is null)
            return;

        var (tabs, selected, split) = _projectTabs.Capture();
        sessionStore.Save(new SessionState(settingsService.NotesRoot, tabs, selected, window, NoteZoom.Level, split));
    }

    #endregion

    private bool _startLogged;

    /// <summary>Writes down how Jot started, once. It is after the settings are read, so it goes to the notes folder's logs when there is one.</summary>
    private void LogStarted()
    {
        if (_startLogged)
            return;

        _startLogged = true;
        log.Info($"Jot {VersionInfo.VERSION} started on {RuntimeInformation.OSDescription} ({RuntimeInformation.FrameworkDescription}).");
        log.Info($"Data folder: {appConfig.DataLocation}");
        log.Info($"Notes folder: {(string.IsNullOrWhiteSpace(settingsService.NotesRoot) ? "not set" : Path.GetFullPath(settingsService.NotesRoot))}");
    }

    #region Plugins

    private Task? _pluginStart;
    private bool _pluginsReady;
    private bool _startedAnnounced;
    private bool _closingAnnounced;
    private bool _closingLogged;

    /// <summary>
    /// Finds the plugins and starts them, once, now that the notes folder is known. Loading reads DLLs, so it is done
    /// off the UI thread. A plugin that is slow to start holds this up for at most its time limit.
    /// </summary>
    private Task StartPluginsAsync() => _pluginStart ??= StartPluginsCoreAsync();

    private async Task StartPluginsCoreAsync()
    {
        // Before anything is looked at: a restart was asked for so folders could be removed, and nothing has them open yet.
        await RemoveWaitingPluginsAsync();

        // Looking only reads: no plugin's code runs until the user has said yes to it.
        var candidates = await Task.Run(pluginCatalog.Discover);
        var allowed = candidates.Where(x => !x.NeedsAnswer).Select(x => x.FolderPath).ToList();

        var pending = candidates.Where(x => x.NeedsAnswer).ToList();
        if (pending.Count > 0)
            allowed.AddRange(await AskAboutAsync(pending));

        await Task.Run(() => pluginCatalog.Load(allowed));
        await pluginCatalog.InitializeAsync();
        _pluginsReady = true;

        // After the popup, so it isn't hidden behind it.
        TellAboutDuplicatePlugins();

        var notAllowed = pluginCatalog.Plugins.Count(x => x.Status == Jot.Services.Plugins.Models.PluginStatus.NotAllowed);
        var failed = pluginCatalog.Plugins.Count(x => x.Status is Jot.Services.Plugins.Models.PluginStatus.Failed or Jot.Services.Plugins.Models.PluginStatus.Refused);
        log.Info(pluginCatalog.Plugins.Count == 0
            ? "No plugins found."
            : $"Plugins: {pluginCatalog.Plugins.Count - failed - notAllowed} loaded{(failed > 0 ? $", {failed} failed or refused (see plugins.log)" : string.Empty)}{(notAllowed > 0 ? $", {notAllowed} not allowed" : string.Empty)}.");
    }

    /// <summary>
    /// A plugin installed again in a place that a copy of it already reaches (in the notes folder and in a project, say) is
    /// used from the place above and not from the other. The user is told which, since one of their folders has a plugin
    /// that isn't doing anything.
    /// </summary>
    private void TellAboutDuplicatePlugins()
    {
        var duplicates = pluginCatalog.Duplicates;
        if (duplicates.Count == 0)
            return;

        var notes = pluginCatalog.NotesFolderAtLoad;
        var lines = duplicates.Select(x => $"{x.Name}: using the one in {x.Kept.Place.Describe(notes)}, not the one in {x.NotUsed.Place.Describe(notes)}.");
        notices.Warn(
            duplicates.Count == 1 ? "A plugin is installed twice" : $"{duplicates.Count} plugins are installed twice",
            string.Join("\n", lines) + "\nThe one that reaches furthest is used. Remove the other in Administration if you don't need it.");
    }

    /// <summary>
    /// If Jot was restarted to remove plugin folders, waits for the old copy to be gone and removes them now, forgetting
    /// that they were allowed. What couldn't be removed is told to the user once.
    /// </summary>
    private async Task RemoveWaitingPluginsAsync()
    {
        await restarter.WaitForPreviousCopyAsync();
        if (pluginRemovals.Pending.Count == 0)
            return;

        var outcomes = await pluginRemovals.ProcessPendingAsync();
        var failed = outcomes.Where(x => x.Problem is not null).ToList();
        log.Info($"Plugins removed at start-up: {outcomes.Count - failed.Count} of {outcomes.Count}.");
        if (failed.Count > 0)
            notices.Warn(
                failed.Count == 1 ? "Couldn't remove a plugin" : $"Couldn't remove {failed.Count} plugins",
                string.Join("\n", failed.Select(x => $"{x.FolderPath}: {x.Problem}")));
    }

    /// <summary>The window couldn't close (a page couldn't save), so a restart to remove plugins is off and nothing is removed.</summary>
    public void CancelRestart() => restarter.Cancel();

    /// <summary>The window is going to close. If it was closed to restart, the new copy is started now.</summary>
    public void StartRestartIfRequested() => restarter.StartNewCopyIfRequested();

    /// <summary>
    /// Asks the user about the plugins nobody has said yes to, remembers what they allowed, and gives the folders to
    /// load. If asking goes wrong none of them is allowed.
    /// </summary>
    private async Task<List<string>> AskAboutAsync(IReadOnlyList<PluginCandidate> pending)
    {
        var notes = pluginCatalog.NotesFolderAtLoad;
        log.Info($"Asking about {pending.Count} plugin(s) that need an answer: {string.Join(", ", pending.Select(x => Describe(x, notes)))}.");

        PluginApprovalResult result;
        try
        {
            result = await approvalPrompt.AskAsync(pending, notes);
        }
        catch (Exception ex)
        {
            // A popup that can't be shown is not a yes.
            log.Error("The plugin approval popup failed. None of these plugins is loaded this time.", ex);
            return [];
        }

        foreach (var candidate in result.Allowed)
            log.Info($"Plugin {Describe(candidate, notes)} allowed.");
        foreach (var candidate in result.NotNow)
            log.Info($"Plugin {Describe(candidate, notes)} not allowed this time.");
        foreach (var candidate in result.Removed)
            log.Info($"Plugin {Describe(candidate, notes)} removed.");

        if (result.Allowed.Count == 0)
            return [];

        var saved = approvals.Approve(result.Allowed.Select(x => new PluginApproval(x.FolderPath, x.Fingerprint!, x.FolderName, DateTime.UtcNow)));
        if (!saved)
        {
            log.Warning($"The plugins allowed could not be remembered ({approvals.FilePath}). They are loaded this time; Jot will ask again next launch.");
            approvalPrompt.TellNotSaved();
        }

        return result.Allowed.Select(x => x.FolderPath).ToList();
    }

    /// <summary>A plugin as the log names it: its folder name and where it is, never what is in it.</summary>
    private static string Describe(PluginCandidate candidate, string? notesFolder) =>
        $"{candidate.FolderName} ({PluginRow.DescribePlace(candidate.Place, notesFolder)})";

    /// <summary>Tells the plugins Jot is up, once, when the first page is showing.</summary>
    private void AnnounceStarted()
    {
        if (!_pluginsReady || _startedAnnounced)
            return;

        _startedAnnounced = true;
        plugins.JotStarted(new JotStartedArgs(appConfig.Version, settingsService.NotesRoot ?? string.Empty));
    }

    /// <summary>
    /// Tells the plugins Jot is closing and gives them a moment (they are waited for at most 3 seconds all together).
    /// Does nothing if they never started, and only the first time.
    /// </summary>
    public async Task AnnounceClosingAsync()
    {
        if (!_closingLogged)
        {
            _closingLogged = true;
            log.Info("Jot is closing.");
        }

        if (!_pluginsReady || _closingAnnounced)
            return;

        _closingAnnounced = true;
        _projectTabs?.AnnounceAllClosed();
        await plugins.JotClosingAsync(new JotClosingArgs(settingsService.NotesRoot ?? string.Empty));
    }

    #endregion

    [RelayCommand]
    public async Task BrowseNotesRoot()
    {
        var picked = await folderPickerService.PickFolderAsync("Choose the folder to keep your notes in", NotesRootPath);
        if (picked is not null)
            NotesRootPath = picked;
    }

    [RelayCommand]
    public void UseSuggestedNotesRoot() => NotesRootPath = appConfig.SuggestedNotesRoot;

    [RelayCommand(CanExecute = nameof(CanUseNotesRoot))]
    public async Task UseNotesRoot()
    {
        var result = settingsService.SetNotesRoot(NotesRootPath);
        if (!result.Succeeded)
        {
            NotesRootError = result.Reason;
            log.Warning($"Couldn't use {NotesRootPath} as the notes folder: {result.Reason}");
            return;
        }

        NotesRootError = null;
        log.Info($"Notes folder set to {NotesRootPath}.");
        await Initialize();
    }

    private bool CanUseNotesRoot() => !string.IsNullOrWhiteSpace(NotesRootPath);

    [RelayCommand]
    public void ExitApplication() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

    /// <summary>The footer's button: to Administration, and back to the tabs.</summary>
    [RelayCommand]
    public async Task ToggleAdministration()
    {
        // Nothing to show until the notes folder is chosen.
        if (_projectTabs is null)
            return;

        if (CurrentViewModel is not null && !await CurrentViewModel.CanNavigateAwayAsync())
            return;

        await LoadPage(IsAdministrationOpen ? SectionConstants.PROJECT : SectionConstants.ADMINISTRATION);
    }

    /// <summary>True while the footer's list of keyboard shortcuts is showing.</summary>
    [ObservableProperty]
    private bool isShortcutsOpen;

    [RelayCommand]
    public void ToggleShortcuts() => IsShortcutsOpen = !IsShortcutsOpen;

    /// <summary>The tab shortcuts work on the tabs, so only while they are what is showing and nothing is being asked.</summary>
    private bool TabsAreShowing => _projectTabs is not null && !IsAdministrationOpen && !IsSpinning && !IsNotesRootPromptVisible;

    /// <summary>Ctrl+T: another tab.</summary>
    public Task NewTabShortcut() => TabsAreShowing ? _projectTabs!.NewTab() : Task.CompletedTask;

    /// <summary>Ctrl+W: closes the tab showing. One that can't be saved stays open, and says why.</summary>
    public Task CloseTabShortcut() =>
        TabsAreShowing && _projectTabs!.Selected is { } tab ? _projectTabs.Close(tab) : Task.CompletedTask;

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab: the next tab or the one before, going round.</summary>
    public void CycleTabShortcut(bool forward)
    {
        if (TabsAreShowing)
            _projectTabs!.SelectNeighbour(forward ? 1 : -1);
    }

    /// <summary>Goes to a search box, from anywhere: this tab's if it is a list of projects, otherwise a new tab's.</summary>
    [RelayCommand]
    public async Task Search()
    {
        if (_projectTabs is null)
            return;

        if (IsAdministrationOpen)
        {
            await ToggleAdministration();
            if (IsAdministrationOpen)
                return;
        }

        await _projectTabs.SearchAsync();
    }

    public async Task SendMessage(object parent, string message, object? data = null)
    {
        if (message == MessageConstants.NAVIGATE_TO_PAGE && data is PageNavigation navigation)
            await NavigateTo(navigation);
        else if (message == AppMessageConstants.OPEN_PROJECT && data is ProjectInfo project)
        {
            // The list of projects is only ever shown in a new tab, and the project opens in that tab.
            if (_projectTabs?.ChooserTab(parent) is { } chooser)
                await _projectTabs.ChooseAsync(chooser, project);
        }
        else if (message == AppMessageConstants.OPEN_SEARCH_RESULT && data is SearchOpenRequest found)
        {
            if (_projectTabs?.ChooserTab(parent) is { } searching)
                await _projectTabs.OpenBesideAsync(searching, found.Project, found.RelativePath, found.Words);
        }
        else if (message == AppMessageConstants.OPEN_IN_NEW_TAB && parent is ProjectViewModel source && data is string relativePath)
        {
            if (_projectTabs is not null)
                await _projectTabs.OpenInNewTabAsync(source, relativePath);
        }
        else if (message == AppMessageConstants.DELETE_ITEMS && parent is ProjectViewModel deleting && data is IReadOnlyList<string> doomed)
        {
            if (_projectTabs is not null)
                await _projectTabs.DeleteAsync(deleting, doomed);
        }
        else if (message == AppMessageConstants.RENAME_FOLDER && parent is ProjectViewModel renaming && data is FolderRenameRequest rename)
        {
            if (_projectTabs is not null)
                await _projectTabs.RenameFolderAsync(renaming, rename.RelativePath, rename.NewName);
        }
        else if (message == AppMessageConstants.RENAME_FILE && parent is ProjectViewModel renamingFile && data is FileRenameRequest renameFile)
        {
            if (_projectTabs is not null)
                await _projectTabs.RenameFileAsync(renamingFile, renameFile.RelativePath, renameFile.NewName);
        }
        else if (message == AppMessageConstants.ITEMS_MOVED && parent is ProjectViewModel mover && data is IReadOnlyList<MovedItem> moved)
        {
            _projectTabs?.FollowMoves(mover, moved);
        }
        else if (message == AppMessageConstants.PROJECT_RENAMED && data is ProjectInfo renamed)
        {
            // Other tabs on the project follow the new name. A list of projects is read again when its tab is shown.
            _projectTabs?.FollowRename(renamed);
        }
        else if (message == AppMessageConstants.SETTINGS_CHANGED)
        {
            // The open projects may belong to the old notes folder.
            if (_projectTabs is not null)
                await _projectTabs.CloseAll();
        }
    }

    /// <summary>Opens a page for a page that asked to, then hands the page the message it wanted delivered once it is showing.</summary>
    private async Task NavigateTo(PageNavigation navigation)
    {
        if (CurrentViewModel is not null && !await CurrentViewModel.CanNavigateAwayAsync())
            return;

        await LoadPage(navigation.PageName);

        if (navigation.Message is not null && CurrentViewModel is not null)
            await CurrentViewModel.SendMessage(this, navigation.Message, navigation.Data);
    }

    private async Task LoadPage(string pageName)
    {
        IsSpinning = true;
        try
        {
            var item = await _pageFactory.GetPage(this, pageName);

            CurrentViewModel = item.PageViewModel;
            CurrentView = item.Control;

            IsAdministrationOpen = pageName == SectionConstants.ADMINISTRATION;
        }
        finally
        {
            IsSpinning = false;
        }
    }
}
