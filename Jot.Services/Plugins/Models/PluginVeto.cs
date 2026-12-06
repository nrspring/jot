namespace Jot.Services.Plugins.Models;

/// <summary>A plugin refusing an action. Shown to the user through the screen's usual error surface.</summary>
/// <param name="PluginName">The plugin that refused.</param>
/// <param name="Reason">Its reason, as it wrote it for the user.</param>
public sealed record PluginVeto(string PluginName, string Reason)
{
    /// <summary>What to show: the plugin's name and its reason.</summary>
    public string Message => $"{PluginName}: {Reason}";
}
