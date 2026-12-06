using NRS.Mvvm.Implementations;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Models;
using Jot.App.Sections.Home;
using Jot.App.Sections.Administration;
using Jot.App.Sections.Project;
using Jot.App.Support.Constants;
using Jot.Services.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Support.Services;

public class JotPageFactory(
    ISettingsService settingsService,
    IProjectService projectService,
    IProjectContentService projectContentService,
    IFileDialogService fileDialogService,
    IFolderPickerService folderPickerService,
    IProjectSelection projectSelection,
    IAppConfig appConfig) : PageFactory
{
    public override Task PopulatePageViewModelFactories(ISendMessage mainWindow)
    {
        // Menu order follows registration order.
        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Projects",
            ShortTitle = "PR",
            Name = SectionConstants.HOME,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.HOME,
                PageViewModel = new HomeViewModel(mainWindow, settingsService, projectService),
                Control = new HomeView()
            }
        });

        // First reached by choosing a project on the Projects page; until then it can't be clicked in the menu.
        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Project",
            ShortTitle = "PJ",
            Name = SectionConstants.PROJECT,
            IsNavigable = false,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.PROJECT,
                PageViewModel = new ProjectViewModel(mainWindow, projectSelection.Current
                    ?? throw new InvalidOperationException("No project has been chosen."), projectContentService, projectService),
                Control = new ProjectView()
            }
        });

        // Administration sits after the working pages.
        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Administration",
            ShortTitle = "AD",
            Name = SectionConstants.ADMINISTRATION,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.ADMINISTRATION,
                PageViewModel = new AdministrationViewModel(mainWindow, settingsService, projectService, fileDialogService, folderPickerService, appConfig),
                Control = new AdministrationView()
            }
        });

        return Task.CompletedTask;
    }
}
