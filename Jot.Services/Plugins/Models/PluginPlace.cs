using Jot.Plugins;

namespace Jot.Services.Plugins.Models;

/// <summary>A folder that has a <c>plugins</c> folder in it, and what that makes the plugins there.</summary>
/// <param name="Scope">Whether it is the notes folder, a project, or a folder inside a project.</param>
/// <param name="Path">The folder's full path (not the <c>plugins</c> folder inside it). A plugin hears about what is at or below this.</param>
public sealed record PluginPlace(PluginScope Scope, string Path)
{
    /// <summary>The <c>plugins</c> folder in this place.</summary>
    public string PluginsFolder => System.IO.Path.Combine(Path, PluginFolders.Name);

    /// <summary>
    /// Where it is, as a person would say it: "Notes folder", "Project: work", or "Folder: work\meetings". The last two give
    /// the folder relative to the notes folder (the projects and folders are called what they are on disk). A place outside
    /// the notes folder is given in full.
    /// </summary>
    public string Describe(string? notesFolder)
    {
        if (Scope == PluginScope.Root)
            return "Notes folder";

        var path = Path;
        if (notesFolder is { Length: > 0 })
        {
            var relative = System.IO.Path.GetRelativePath(notesFolder, Path);
            if (relative != ".." && !relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) && !System.IO.Path.IsPathRooted(relative))
                path = relative;
        }

        return (Scope == PluginScope.Project ? "Project: " : "Folder: ") + path;
    }
}
