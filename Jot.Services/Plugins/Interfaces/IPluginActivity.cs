using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>
/// What the screen shows about plugins in the footer: that Jot is waiting for one, and anything it wants to say about
/// one. Events may be raised on any thread, so a screen moves what it gets to its own thread before using it.
/// </summary>
public interface IPluginActivity
{
    /// <summary>
    /// The wait that has gone on longest has changed: one began (after a short moment, so quick answers never show),
    /// a plugin answered, or it ended, when this is null.
    /// </summary>
    event Action<PluginWait?>? WaitChanged;

    /// <summary>Jot has something to say about a plugin, such as that it was too slow and is being skipped.</summary>
    event Action<PluginNotice>? Noticed;

    /// <summary>A plugin's hook said it did something: the footer shows it, and keeps it for the list of the session.</summary>
    event Action<PluginReport>? Reported;

    /// <summary>The wait that has gone on longest, or null when Jot isn't waiting for any plugin.</summary>
    PluginWait? Current { get; }
}
