namespace Jot.Plugins;

/// <summary>
/// Where a plugin was found, which is also how much of Jot it hears about. A plugin hears about what happens at or
/// below the folder its <c>plugins</c> folder is in.
/// </summary>
public enum PluginScope
{
    /// <summary>In the notes folder: hears about every project.</summary>
    Root,

    /// <summary>In a project's folder: hears about that project only.</summary>
    Project,

    /// <summary>In a folder inside a project: hears about that folder and the folders below it.</summary>
    Folder,
}
