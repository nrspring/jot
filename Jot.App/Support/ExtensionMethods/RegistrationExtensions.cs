using Microsoft.Extensions.DependencyInjection;
using Jot.Mvvm.Interfaces;
using Jot.App.MainWindow;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;
using Jot.Services.Plugins.Interfaces;

namespace Jot.App.Support.ExtensionMethods;

public static class RegistrationExtensions
{
    public static IServiceCollection RegisterAppDependencies(this IServiceCollection services)
    {
        services.AddSingleton<IPageFactory, JotPageFactory>();
        services.AddSingleton<IAppConfig, AppConfig>();
        services.AddSingleton<ISessionStore, SessionStore>();
        services.AddSingleton<IRecentNotes, RecentNotes>();
        services.AddSingleton<PictureCleanupSchedule>();
        services.AddSingleton<PluginStatusViewModel>();
        services.AddSingleton<IFolderPickerService, FolderPickerService>();
        services.AddSingleton<IFileDialogService, FileDialogService>();
        services.AddSingleton<IPluginFolderRemover, PluginFolderRemover>();
        services.AddSingleton<IPluginRemovals, PluginRemovals>();
        services.AddSingleton<ISelfLauncher, SelfLauncher>();
        services.AddSingleton<IAppRestarter, AppRestarter>();
        services.AddSingleton<IUserNotices, UserNotices>();
        services.AddSingleton<IPluginApprovalPrompt, PluginApprovalPrompt>();

        // The same instance under both: the interface is for the plugin host, the class for the page factory.
        services.AddSingleton<PluginUi>();
        services.AddSingleton<IPluginUi>(x => x.GetRequiredService<PluginUi>());

        return services;
    }
}
