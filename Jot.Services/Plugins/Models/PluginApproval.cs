namespace Jot.Services.Plugins.Models;

/// <summary>A plugin the user has said yes to: this folder, with the contents <see cref="Fingerprint"/> stands for.</summary>
/// <param name="FolderPath">The plugin's folder, <c>…\plugins\Name</c>, as a full path.</param>
/// <param name="Fingerprint">What <see cref="PluginFingerprint.Of"/> gave for the folder when it was allowed.</param>
/// <param name="Name">The folder's name, so a person reading the file knows what an entry is.</param>
/// <param name="AllowedUtc">When it was allowed.</param>
public sealed record PluginApproval(string FolderPath, string Fingerprint, string Name, DateTime AllowedUtc);

/// <summary>Where a plugin folder stands with the user's list of allowed plugins.</summary>
public enum ApprovalState
{
    /// <summary>Allowed, with the contents it has now.</summary>
    Approved,

    /// <summary>Never mentioned: no entry for this folder.</summary>
    New,

    /// <summary>The folder was allowed, but its contents are not what was allowed, or can't be read now.</summary>
    Changed,
}
