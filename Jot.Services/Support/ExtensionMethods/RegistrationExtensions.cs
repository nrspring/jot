using Microsoft.Extensions.DependencyInjection;
using Jot.Services.Logging;
using Jot.Services.Plugins.Implementations;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Implementations;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Support.ExtensionMethods;

public static class RegistrationExtensions
{
    public static IServiceCollection RegisterServicesDependencies(this IServiceCollection services)
    {
        services.AddSingleton<ISettingsService, SettingsService>();

        // The logs folder, and Jot's own log. The project services and the plugin dispatcher are wrapped so that what
        // they do is written down: the classes are registered as themselves, and the interface gets the wrapper.
        services.AddSingleton<LogFolder>();
        services.AddSingleton<AppLog>();
        services.AddSingleton<IAppLog>(x => x.GetRequiredService<AppLog>());

        services.AddSingleton<ProjectService>();
        services.AddSingleton<IProjectService>(x => new LoggedProjectService(x.GetRequiredService<ProjectService>(), x.GetRequiredService<IAppLog>()));
        services.AddSingleton<ProjectContentService>();
        services.AddSingleton<IProjectContentService>(x => new LoggedProjectContentService(x.GetRequiredService<ProjectContentService>(), x.GetRequiredService<IAppLog>()));

        // The same instance under both: the interface is for Administration, the class for what calls the plugins.
        services.AddSingleton<PluginLog>();
        services.AddSingleton<IPluginLog>(x => x.GetRequiredService<PluginLog>());
        services.AddSingleton<IPluginApprovals, PluginApprovals>();
        services.AddSingleton<PluginCatalog>();
        services.AddSingleton<IPluginCatalog>(x => x.GetRequiredService<PluginCatalog>());
        services.AddSingleton<PluginActivity>();
        services.AddSingleton<IPluginActivity>(x => x.GetRequiredService<PluginActivity>());
        services.AddSingleton<PluginDispatcher>();
        services.AddSingleton<IPluginDispatcher>(x => new LoggedPluginDispatcher(x.GetRequiredService<PluginDispatcher>(), x.GetRequiredService<IAppLog>()));
        return services;
    }
}
