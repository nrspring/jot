namespace Jot.App.Support.Services;

/// <summary>Removes a plugin's folder when the user chooses Remove in the approval popup.</summary>
public interface IPluginFolderRemover
{
    /// <summary>True if a removed folder can be taken back out of the Recycle Bin; false if removing is final.</summary>
    bool UsesRecycleBin { get; }

    /// <summary>
    /// Removes the plugin folder <paramref name="folder"/> and everything in it. Returns null if it is gone, or why it
    /// couldn't be removed, worded for the user. Never throws. Only a folder inside a <c>plugins</c> folder is removed.
    /// </summary>
    Task<string?> RemoveAsync(string folder);
}
