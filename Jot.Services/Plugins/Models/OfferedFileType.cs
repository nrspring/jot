using Jot.Plugins;

namespace Jot.Services.Plugins.Models;

/// <summary>A kind of file a plugin offers in a folder, as the Files panel lists it.</summary>
/// <param name="PluginName">The plugin's name, for telling two plugins' types of the same name apart.</param>
/// <param name="PluginKey">Names the plugin class that offers it, to ask for the file by.</param>
/// <param name="Type">The type itself.</param>
public sealed record OfferedFileType(string PluginName, string PluginKey, NewFileType Type);
