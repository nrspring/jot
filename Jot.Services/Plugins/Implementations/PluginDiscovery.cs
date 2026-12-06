using Jot.Plugins;
using Jot.Services.Plugins.Models;
using Jot.Services.Projects.Implementations;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Finds the places that have a <c>plugins</c> folder: the notes folder, each project, and the folders inside the
/// projects. Only looks; it loads nothing. The places come back in the order their plugins are called: the notes
/// folder, then each project in alphabetical order with the folders in it, parent before child.
/// </summary>
internal static class PluginDiscovery
{
    /// <param name="notesRoot">The folder holding the projects.</param>
    /// <param name="skipped">Told about a folder that couldn't be read, so it can be logged. It is left out and the rest go on.</param>
    public static List<PluginPlace> Find(string? notesRoot, Action<string>? skipped = null)
    {
        var places = new List<PluginPlace>();
        if (PluginFolders.NormalizeNotesRoot(notesRoot) is not { } root || !Directory.Exists(root))
            return places;

        // The notes folder is always a place, even with no plugins folder yet; the loader finds it empty.
        places.Add(new PluginPlace(PluginScope.Root, root));

        IEnumerable<DirectoryInfo> projects;
        try
        {
            projects = ProjectService.EnumerateProjectFolders(root)
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            skipped?.Invoke($"{root}: {ex.Message}");
            return places;
        }

        foreach (var project in projects)
        {
            if (Directory.Exists(Path.Combine(project.FullName, PluginFolders.Name)))
                places.Add(new PluginPlace(PluginScope.Project, project.FullName));

            Walk(project.FullName, 0, places, skipped);
        }

        return places;
    }

    /// <summary>
    /// Looks in the folders below <paramref name="folder"/> for <c>plugins</c> folders, depth first and in
    /// alphabetical order. <paramref name="depth"/> is how far <paramref name="folder"/> is below its project.
    /// </summary>
    private static void Walk(string folder, int depth, List<PluginPlace> places, Action<string>? skipped)
    {
        if (depth >= PluginFolders.MaxDepth)
            return;

        List<DirectoryInfo> children;
        try
        {
            children = new DirectoryInfo(folder).EnumerateDirectories()
                .Where(x => !x.Name.StartsWith('.')
                    && !x.Attributes.HasFlag(FileAttributes.Hidden)
                    && !x.Attributes.HasFlag(FileAttributes.System)
                    // A link could lead back up the tree, or out of the project altogether.
                    && !x.Attributes.HasFlag(FileAttributes.ReparsePoint)
                    && !x.Name.EndsWith(ProjectContentService.AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            skipped?.Invoke($"{folder}: {ex.Message}");
            return;
        }

        foreach (var child in children)
        {
            if (PluginFolders.IsPluginsFolder(child.Name))
                continue; // Holds plugins, so it isn't a folder to look in. Its parent was checked for it already.

            if (Directory.Exists(Path.Combine(child.FullName, PluginFolders.Name)))
                places.Add(new PluginPlace(PluginScope.Folder, child.FullName));

            Walk(child.FullName, depth + 1, places, skipped);
        }
    }
}
