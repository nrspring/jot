using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Models;
using NRS.Mvvm.Support.Constants;
using NRS.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;
using System.Collections.ObjectModel;

namespace Jot.App.MainWindow;

public partial class MainWindowViewModel(
    IPageFactory pageFactory,
    ISettingsService settingsService,
    IFolderPickerService folderPickerService,
    IProjectSelection projectSelection,
    IAppConfig appConfig) : SpinningViewModelBase, ISendMessage
{
    private readonly IPageFactory _pageFactory = pageFactory;

    [ObservableProperty]
    private PageViewModel? currentViewModel;

    [ObservableProperty]
    private Control? currentView;

    [ObservableProperty]
    private ObservableCollection<PageFactoryCatalogItem> pageCatalog = [];

    [ObservableProperty]
    private bool isMenuOpen = true;

    /// <summary>Shown at the foot of the sidebar.</summary>
    public string Version => VersionInfo.VERSION;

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

        if (!settingsService.HasUsableNotesRoot)
        {
            // Either a first run, or the folder chosen last time has gone (renamed, deleted, drive missing).
            var previous = settingsService.NotesRoot;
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
            await _pageFactory.PopulatePageViewModelFactories(this);
            PopulatePageCatalog();
            await LoadPage(SectionConstants.HOME);
        }
        finally
        {
            IsSpinning = false;
        }
    }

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
            return;
        }

        NotesRootError = null;
        await Initialize();
    }

    private bool CanUseNotesRoot() => !string.IsNullOrWhiteSpace(NotesRootPath);

    [RelayCommand]
    public void ExitApplication() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

    [RelayCommand]
    public void HandleHamburgerClicked() => IsMenuOpen = !IsMenuOpen;

    [RelayCommand]
    public async Task HandleMenuItemClicked(string pageName)
    {
        // The Project item can't be clicked until a project has been opened from the Projects page.
        if (PageCatalog.FirstOrDefault(x => x.Name == pageName) is { IsNavigable: false })
            return;

        if (CurrentViewModel is not null && !await CurrentViewModel.CanNavigateAwayAsync())
            return;

        await LoadPage(pageName);
    }

    public async Task SendMessage(object parent, string message, object? data = null)
    {
        if (message == MessageConstants.NAVIGATE_TO_PAGE && data is PageNavigation navigation)
            await NavigateTo(navigation);
        else if (message == AppMessageConstants.OPEN_PROJECT && data is ProjectInfo project)
            await OpenProject(project);
        else if (message == AppMessageConstants.PROJECT_RENAMED && data is ProjectInfo renamed)
        {
            // The menu's label follows the new name, and the Projects page (built once and kept) is rebuilt to show it.
            ShowSelectedProject(renamed);
            await _pageFactory.GetPage(this, SectionConstants.HOME, useNew: true);
        }
        else if (message == AppMessageConstants.SETTINGS_CHANGED)
        {
            // The open project may belong to the old notes folder.
            ShowSelectedProject(null);

            // Pages are cached once built, so rebuild the one that shows the notes folder's projects.
            await _pageFactory.GetPage(this, SectionConstants.HOME, useNew: true);
        }
    }

    /// <summary>Opens the Project page for the chosen project, built fresh so it never shows the previous one.</summary>
    private async Task OpenProject(ProjectInfo project)
    {
        if (CurrentViewModel is not null && !await CurrentViewModel.CanNavigateAwayAsync())
            return;

        ShowSelectedProject(project);
        await _pageFactory.GetPage(this, SectionConstants.PROJECT, useNew: true);
        await LoadPage(SectionConstants.PROJECT);
    }

    /// <summary>
    /// Remembers the open project and shows its name under the Project item in the menu. While there is one, the item
    /// leads back to it as it was left: the page is kept until another project is opened.
    /// </summary>
    private void ShowSelectedProject(ProjectInfo? project)
    {
        projectSelection.Current = project;

        if (PageCatalog.FirstOrDefault(x => x.Name == SectionConstants.PROJECT) is { } item)
        {
            item.SubLabel = project?.Name;
            item.IsNavigable = project is not null;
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

    private void PopulatePageCatalog()
    {
        var catalog = _pageFactory.GetPageCatalog(this);
        PageCatalog.Clear();
        foreach (var catalogItem in catalog)
        {
            PageCatalog.Add(catalogItem);
        }
    }

    private async Task LoadPage(string pageName)
    {
        IsSpinning = true;
        try
        {
            var item = await _pageFactory.GetPage(this, pageName);

            CurrentViewModel = item.PageViewModel;
            CurrentView = item.Control;

            foreach (var catalogItem in PageCatalog)
            {
                catalogItem.IsCurrent = catalogItem.Name == pageName;
            }
        }
        finally
        {
            IsSpinning = false;
        }
    }
}
