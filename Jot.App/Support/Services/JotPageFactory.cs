using NRS.Mvvm.Implementations;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Models;
using Jot.App.Sections.Home;
using Jot.App.Sections.Administration;
using Jot.App.Support.Constants;
using Jot.Services.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Support.Services;

public class JotPageFactory(
    ISettingsService settingsService,
    IProjectService projectService,
    IFileDialogService fileDialogService,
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

        // Administration sits after the working pages.
        _pageViewModelFactories.Add(new PageFactoryItemGenerator
        {
            Title = "Administration",
            ShortTitle = "AD",
            Name = SectionConstants.ADMINISTRATION,
            FactoryFunction = () => new PageFactoryItem
            {
                Name = SectionConstants.ADMINISTRATION,
                PageViewModel = new AdministrationViewModel(mainWindow, settingsService, fileDialogService, appConfig),
                Control = new AdministrationView()
            }
        });

        return Task.CompletedTask;
    }
}
