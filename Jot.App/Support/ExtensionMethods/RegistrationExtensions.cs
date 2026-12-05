using Microsoft.Extensions.DependencyInjection;
using NRS.Mvvm.Interfaces;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;

namespace Jot.App.Support.ExtensionMethods;

public static class RegistrationExtensions
{
    public static IServiceCollection RegisterAppDependencies(this IServiceCollection services)
    {
        services.AddSingleton<IPageFactory, JotPageFactory>();
        services.AddSingleton<IProjectSelection, ProjectSelection>();
        services.AddSingleton<IAppConfig, AppConfig>();
        services.AddSingleton<IFolderPickerService, FolderPickerService>();
        services.AddSingleton<IFileDialogService, FileDialogService>();

        return services;
    }
}
