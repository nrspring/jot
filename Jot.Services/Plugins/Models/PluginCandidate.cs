namespace Jot.Services.Plugins.Models;

/// <summary>
/// A plugin folder that Jot could load, found without running any of its code. The user decides whether it is
/// allowed to; a folder Jot turns away on its own (no DLL, not a .NET assembly, a contract it doesn't support) is not a
/// candidate and is listed as failed or refused.
/// </summary>
/// <param name="FolderPath">The plugin's folder, <c>…\plugins\Name</c>, as a full path.</param>
/// <param name="Place">Where it was found.</param>
/// <param name="Version">The version of its DLL.</param>
/// <param name="Fingerprint">What its files come to (see <see cref="PluginFingerprint"/>). Null if they couldn't all be read, and then it can't be allowed.</param>
/// <param name="State">Whether the user has allowed this folder with these contents.</param>
/// <param name="FileCount">How many files the fingerprint covers.</param>
/// <param name="TotalBytes">How big they are together.</param>
public sealed record PluginCandidate(
    string FolderPath,
    PluginPlace Place,
    Version? Version,
    string? Fingerprint,
    ApprovalState State,
    int FileCount,
    long TotalBytes)
{
    /// <summary>The plugin's folder name, which is also the name of its DLL.</summary>
    public string FolderName => Path.GetFileName(FolderPath);

    /// <summary>True if the user hasn't allowed it as it is now, so someone has to be asked.</summary>
    public bool NeedsAnswer => State != ApprovalState.Approved;

    /// <summary>False if its files couldn't be read: there is nothing to allow, because Jot couldn't say what it would run.</summary>
    public bool CanBeAllowed => Fingerprint is not null;
}
