namespace Jot.Services.Plugins;

/// <summary>The one folder name Jot keeps for plugins, wherever it turns up.</summary>
internal static class PluginFolders
{
    /// <summary>A folder with this name, in any case, holds plugins and is not a project or a folder of notes.</summary>
    public const string Name = "plugins";

    /// <summary>How many folders below a project are searched for a <c>plugins</c> folder.</summary>
    public const int MaxDepth = 8;

    /// <summary>
    /// The notes folder as a full path with no trailing separator, so every place under it is written the same way.
    /// Null if there is none, or it isn't a usable path.
    /// </summary>
    public static string? NormalizeNotesRoot(string? notesRoot)
    {
        if (string.IsNullOrWhiteSpace(notesRoot))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(notesRoot));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsPluginsFolder(string folderName) => string.Equals(folderName, Name, StringComparison.OrdinalIgnoreCase);
}
