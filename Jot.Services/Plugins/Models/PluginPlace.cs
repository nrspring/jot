using Jot.Plugins;

namespace Jot.Services.Plugins.Models;

/// <summary>A folder that has a <c>plugins</c> folder in it, and what that makes the plugins there.</summary>
/// <param name="Scope">Whether it is the notes folder, a project, or a folder inside a project.</param>
/// <param name="Path">The folder's full path (not the <c>plugins</c> folder inside it). A plugin hears about what is at or below this.</param>
public sealed record PluginPlace(PluginScope Scope, string Path)
{
    /// <summary>The <c>plugins</c> folder in this place.</summary>
    public string PluginsFolder => System.IO.Path.Combine(Path, PluginFolders.Name);
}
