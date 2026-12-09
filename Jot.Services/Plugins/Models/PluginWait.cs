namespace Jot.Services.Plugins.Models;

/// <summary>
/// Jot waiting for plugins to answer a "before" hook, such as before saving a note. It is shown in the footer, with a
/// way to stop waiting.
/// </summary>
public sealed class PluginWait
{
    private readonly List<string> _pending;
    private readonly Action _skip;

    internal PluginWait(string action, IEnumerable<string> plugins, Action skip)
    {
        Action = action;
        _pending = plugins.ToList();
        _skip = skip;
    }

    /// <summary>What is held up, worded to follow "before": "saving", "renaming a note".</summary>
    public string Action { get; }

    /// <summary>The plugins that haven't answered yet.</summary>
    public IReadOnlyList<string> Pending
    {
        get
        {
            lock (_pending)
                return _pending.ToList();
        }
    }

    /// <summary>What to say, such as "Waiting for Activity before saving…".</summary>
    public string Text => $"Waiting for {string.Join(", ", Pending)} before {Action}…";

    /// <summary>Stops waiting: the action goes ahead as though the plugins had no objection. Safe to call at any time.</summary>
    public void Skip() => _skip();

    internal void Answered(string plugin)
    {
        lock (_pending)
            _pending.Remove(plugin);
    }
}

/// <summary>Something Jot wants the user to know about a plugin, shown in the footer for a while.</summary>
/// <param name="PluginName">The plugin it is about.</param>
/// <param name="Message">What to say, written for the user and complete in itself.</param>
public sealed record PluginNotice(string PluginName, string Message);

/// <summary>Something a plugin said it did, told back to Jot by a hook that returned a <c>Report</c>.</summary>
/// <param name="When">When Jot heard it.</param>
/// <param name="PluginName">The plugin that did it.</param>
/// <param name="What">What it did, as the plugin worded it, cleaned up for showing.</param>
public sealed record PluginReport(DateTime When, string PluginName, string What);
