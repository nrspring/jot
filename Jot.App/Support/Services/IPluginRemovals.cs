namespace Jot.App.Support.Services;

/// <summary>What happened to one folder when a removal was carried out.</summary>
/// <param name="FolderPath">The plugin folder.</param>
/// <param name="Problem">Null if it is gone; otherwise why it couldn't be removed, worded for the user.</param>
public sealed record PluginRemovalOutcome(string FolderPath, string? Problem);

/// <summary>
/// Removes plugins' folders and resets their approval, now or, for a plugin Jot has loaded and so has locked, at the
/// next start. A removed plugin is no longer allowed: one put back in the same place is asked about again.
/// </summary>
public interface IPluginRemovals
{
    /// <summary>True if a removed folder goes to the Recycle Bin and can be put back; false if removing is final.</summary>
    bool UsesRecycleBin { get; }

    /// <summary>The file that lists the removals waiting for the next start, in the data folder. It may not exist.</summary>
    string FilePath { get; }

    /// <summary>The folders waiting to be removed at the next start. Empty if there are none, or the file can't be read.</summary>
    IReadOnlyList<string> Pending { get; }

    /// <summary>
    /// Adds a folder to the list for the next start. False if it wasn't added: the path isn't a full path to a folder
    /// directly inside a <c>plugins</c> folder, or the list couldn't be saved (which is logged). Never throws.
    /// </summary>
    bool AddPending(string folderPath);

    /// <summary>Forgets the list of waiting removals without carrying any out, for a restart that didn't happen. Never throws.</summary>
    void DropPending();

    /// <summary>
    /// Removes the folder (to the Recycle Bin where there is one) and forgets that it was allowed, even if the folder
    /// couldn't be removed. Returns null if it is gone, or why it isn't. Never throws.
    /// </summary>
    Task<string?> RemoveNowAsync(string folderPath);

    /// <summary>
    /// Carries out the waiting removals, each as <see cref="RemoveNowAsync"/>, then empties the list, whatever happened to
    /// each, so a folder that can't be removed isn't tried at every start. Gives what happened to each. Never throws.
    /// </summary>
    Task<IReadOnlyList<PluginRemovalOutcome>> ProcessPendingAsync();
}
