using Microsoft.Extensions.DependencyInjection;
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
        services.AddSingleton<IProjectService, ProjectService>();
        services.AddSingleton<IProjectContentService, ProjectContentService>();
        return services;
    }
}
