using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Writes to <c>plugins.log</c> in the logs folder, and remembers each plugin's latest problem for Administration.
/// It holds what Jot notes about plugins (loading, hooks that throw or run out of time) and what plugins log
/// themselves, each line tagged with the plugin. Best effort: a log that can't be written never gets in the way of
/// Jot or a plugin.
/// </summary>
internal sealed class PluginLog : IPluginLog
{
    private readonly LogFolder _folder;
    private readonly LogFile _file;
    private readonly object _gate = new();
    private readonly Dictionary<string, PluginProblem> _last = new();
    private readonly Dictionary<string, int> _counts = new();

    /// <summary>The first few failures of a plugin's hook are written in full; after that, one in this many.</summary>
    private const int FullEntries = 3;
    private const int EveryNth = 100;

    public PluginLog(LogFolder folder)
    {
        _folder = folder;
        _file = new LogFile(() => FilePath);
    }

    public string FilePath => Path.Combine(_folder.Path, "plugins.log");

    public IReadOnlyList<PluginProblem> LastProblems
    {
        get
        {
            lock (_gate)
                return _last.Values.OrderByDescending(x => x.When).ToList();
        }
    }

    /// <summary>Notes something that isn't about one plugin's behaviour, such as how many were loaded.</summary>
    public void Info(string message) => Write(LogLevel.Info, null, message, null);

    /// <summary>Notes a plugin that couldn't be loaded. It is in <see cref="PluginInfo"/> already, so it only goes in the file.</summary>
    public void Warning(string message) => Write(LogLevel.Warning, null, message, null);

    public void LoadFailure(PluginInfo plugin) => Write(LogLevel.Warning, Label(plugin), $"{plugin.Status}: {plugin.Error}", null);

    /// <summary>A line a plugin wrote itself, through the logger on its host.</summary>
    public void FromPlugin(PluginInfo plugin, LogLevel level, string message, Exception? error) =>
        Write(level, Label(plugin), message, error);

    /// <summary>How a plugin is named in the log. Two plugins can share a name, so the folder it is in goes with it.</summary>
    private static string Label(PluginInfo plugin) => $"{plugin.Name} @ {plugin.FolderPath}";

    /// <summary>
    /// Notes a plugin throwing, or not finishing in time, when it was called. Always kept as the plugin's latest
    /// problem, but a hook that fails every time is only written to the file the first few times and then now and
    /// then, so one broken plugin can't fill the log.
    /// </summary>
    /// <param name="throttle">False for a problem that is already counted by whatever reports it.</param>
    public void Problem(LoadedPlugin plugin, string hook, string message, Exception? error = null, bool throttle = true)
    {
        var key = Label(plugin.Info);
        var problem = new PluginProblem(plugin.Info.FolderPath, plugin.Info.Name, hook, message, DateTime.Now);
        int count;
        lock (_gate)
        {
            _last[key] = problem;
            _counts[$"{key}|{hook}"] = count = _counts.GetValueOrDefault($"{key}|{hook}") + 1;
        }

        if (!throttle || count <= FullEntries)
            Write(LogLevel.Warning, key, $"{hook}: {message}", error);
        else if (count % EveryNth == 0)
            Write(LogLevel.Warning, key, $"{hook}: {message} (failed {count} times so far; most are not written here)", null);
    }

    private void Write(LogLevel level, string? plugin, string message, Exception? error) =>
        _file.Write(level, plugin is null ? message : $"[{plugin}] {message}", error);
}
