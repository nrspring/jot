using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>
/// The plugins the user has allowed. The list is the user's own, on this computer, in Jot's data folder: nothing in a
/// notes folder, a project or a plugin can add to it, because notes folders are synced, shared and cloned.
/// </summary>
public interface IPluginApprovals
{
    /// <summary>The file the list is kept in, in the data folder. It may not exist yet.</summary>
    string FilePath { get; }

    /// <summary>
    /// Where a plugin folder stands: <see cref="ApprovalState.Approved"/> only if the user allowed this folder (as a
    /// path, so a copy elsewhere is another plugin) and <paramref name="fingerprint"/> is what it was then. A null
    /// fingerprint, which is a folder that couldn't be read, is never approved.
    /// </summary>
    ApprovalState StateOf(string folderPath, string? fingerprint);

    /// <summary>True if <see cref="StateOf"/> says <see cref="ApprovalState.Approved"/>.</summary>
    bool IsApproved(string folderPath, string? fingerprint);

    /// <summary>
    /// Records that the user allowed these, replacing any earlier entry for the same folder, and saves the list. False if
    /// it couldn't be saved, which is logged; the entries still count for as long as Jot runs, so the user isn't asked
    /// twice in one run. Never throws.
    /// </summary>
    bool Approve(IEnumerable<PluginApproval> approvals);

    /// <summary>
    /// Forgets that the user allowed this folder, so a plugin put there again is new and is asked about. Other entries
    /// are left alone, and a folder with no entry changes nothing. Saves the list; false if that failed, which is logged,
    /// though the folder is forgotten for as long as Jot runs. Never throws.
    /// </summary>
    bool Forget(string folderPath);
}
