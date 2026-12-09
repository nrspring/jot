using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>Keeps track of what Jot is waiting for from plugins, and tells whoever is listening.</summary>
internal sealed class PluginActivity : IPluginActivity
{
    private readonly object _gate = new();
    private readonly List<PluginWait> _waits = [];

    public event Action<PluginWait?>? WaitChanged;

    public event Action<PluginNotice>? Noticed;

    public event Action<PluginReport>? Reported;

    /// <summary>The longest a report is kept to.</summary>
    public const int LongestReport = 200;

    /// <summary>
    /// A plugin said it did something. Line breaks become spaces and a long text is cut. Blank text says nothing, so
    /// nothing is shown.
    /// </summary>
    public void Report(string pluginName, string? what)
    {
        var text = what?.ReplaceLineEndings(" ").Trim();
        if (string.IsNullOrEmpty(text))
            return;

        if (text.Length > LongestReport)
            text = text[..(LongestReport - 1)].TrimEnd() + "…";

        try
        {
            Reported?.Invoke(new PluginReport(DateTime.Now, pluginName, text));
        }
        catch (Exception)
        {
            // A screen that can't show it must not stop what Jot was doing.
        }
    }

    public PluginWait? Current
    {
        get
        {
            lock (_gate)
                return _waits.FirstOrDefault();
        }
    }

    public void Begin(PluginWait wait)
    {
        lock (_gate)
            _waits.Add(wait);

        Tell();
    }

    public void End(PluginWait wait)
    {
        lock (_gate)
            _waits.Remove(wait);

        Tell();
    }

    /// <summary>A plugin in the wait has answered, so the text has changed. Nothing is said about a wait that isn't showing.</summary>
    public void Changed(PluginWait wait)
    {
        lock (_gate)
        {
            if (!_waits.Contains(wait))
                return;
        }

        Tell();
    }

    public void Notify(string pluginName, string message)
    {
        try
        {
            Noticed?.Invoke(new PluginNotice(pluginName, message));
        }
        catch (Exception)
        {
            // A screen that can't show it must not stop what Jot was doing.
        }
    }

    private void Tell()
    {
        try
        {
            WaitChanged?.Invoke(Current);
        }
        catch (Exception)
        {
            // A screen that can't show it must not stop what Jot was doing.
        }
    }
}
