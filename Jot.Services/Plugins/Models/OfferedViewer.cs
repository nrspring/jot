namespace Jot.Services.Plugins.Models;

/// <summary>A viewer plugin that can show a kind of file in a folder.</summary>
/// <param name="PluginName">The plugin's name, as it is worded in a message to the user.</param>
/// <param name="PluginKey">Names the plugin class that shows it, to ask it by.</param>
public sealed record OfferedViewer(string PluginName, string PluginKey);
