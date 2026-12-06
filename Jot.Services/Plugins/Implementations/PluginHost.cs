using Jot.Plugins;
using Jot.Services.Interfaces;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Plugins.Implementations;

/// <summary>What one plugin is handed in <c>InitializeAsync</c>. Each plugin has its own, so each has its own folder and name.</summary>
internal sealed class PluginHost(
    string pluginName,
    string pluginFolder,
    PluginPlace place,
    IPluginLogger logger,
    IAppConfig config,
    ISettingsService settings,
    IPluginUi ui) : IJotHost
{
    /// <summary>Longest message shown. More than this is cut, so a plugin can't fill the screen.</summary>
    public const int MaxMessageLength = 500;

    // The same form as ScopePath, so a plugin can compare them.
    public string NotesRoot => PluginFolders.NormalizeNotesRoot(settings.NotesRoot) ?? string.Empty;

    public string DataFolder => config.DataLocation;

    public string PluginFolder { get; } = pluginFolder;

    public PluginScope Scope { get; } = place.Scope;

    public string ScopePath { get; } = place.Path;

    public IPluginLogger Log { get; } = logger;

    public Version JotVersion => config.Version;

    public void Notify(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        message = message.Trim();
        if (message.Length > MaxMessageLength)
            message = message[..(MaxMessageLength - 1)] + "…";

        ui.ShowMessage(pluginName, message);
    }

    public void RefreshProject() => ui.RefreshProject();

    public void RefreshFolder(string fullPath)
    {
        // A relative path would mean something different depending on where Jot was started from.
        if (string.IsNullOrWhiteSpace(fullPath) || !Path.IsPathFullyQualified(fullPath))
            return;

        ui.RefreshFolder(fullPath);
    }
}
