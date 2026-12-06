using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>A plugin that was made, with the hooks it overrides worked out once so calling it can skip the rest.</summary>
internal sealed class LoadedPlugin(IJotPlugin instance, PluginInfo info)
{
    private readonly HashSet<string> _hooks = new(info.Hooks, StringComparer.Ordinal);

    public IJotPlugin Instance { get; } = instance;

    public PluginInfo Info { get; } = info;

    /// <summary>True if the plugin overrides the hook, given as <c>nameof(IJotPlugin.NoteSavingAsync)</c>.</summary>
    public bool Overrides(string hook) => _hooks.Contains(hook);
}
