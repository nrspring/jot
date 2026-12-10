using Jot.Mvvm.Implementations;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.Models;
using Jot.App.Sections.Home;
using Jot.App.Sections.Administration;
using Jot.App.Sections.Project;
using Jot.App.Support.Constants;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Support.Services;

public class JotPageFactory(
    ISettingsService settingsService,
    IProjectService projectService,
    IProjectContentService projectContentService,
    IFileDialogService fileDialogService,
    IFolderPickerService folderPickerService,
    PluginUi pluginUi,
    IPluginDispatcher plugins,
    IPluginCatalog pluginCatalog,
    IPluginLog pluginLog,
    IAppLog log,
    IAppConfig appConfig,
    IPluginRemovals pluginRemovals,
    IAppRestarter appRestarter,
    IRecentNotes recentNotes) : PageFactory
{
    public override Task PopulatePageViewModelFactories(ISendMessage mainWindow)
    {
        // The tabs: each one an open project, or the list of projects to choose from.
        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Project",
            ShortTitle = "PJ",
            Name = SectionConstants.PROJECT,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.PROJECT,
                PageViewModel = new ProjectTabsViewModel(mainWindow, (project, lookForNewFolders) =>
                {
                    var page = new ProjectViewModel(mainWindow, project, projectContentService, projectService, plugins, pluginCatalog, recentNotes) { LooksForNewFolders = lookForNewFolders };
                    return new ProjectTab(page, new ProjectView { DataContext = page });
                }, () =>
                {
                    var chooser = new HomeViewModel(mainWindow, settingsService, projectService, projectContentService, plugins, pluginCatalog, recentNotes);
                    return new ProjectTab(chooser, new HomeView { DataContext = chooser });
                }, plugins, pluginUi, settingsService),
                Control = new ProjectTabsView()
            }
        });

        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Administration",
            ShortTitle = "AD",
            Name = SectionConstants.ADMINISTRATION,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.ADMINISTRATION,
                PageViewModel = new AdministrationViewModel(mainWindow, settingsService, projectService, fileDialogService, folderPickerService, appConfig, pluginCatalog, pluginLog, log, pluginRemovals, appRestarter),
                Control = new AdministrationView()
            }
        });

        return Task.CompletedTask;
    }
}
