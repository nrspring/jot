using Jot.Plugins;
using Jot.Services.Logging;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// The logger one plugin is handed on its host. Lines go to the plugin log tagged with the plugin. It is limited, so
/// a plugin stuck in a loop can't fill the disk: past <see cref="MaxLinesPerSecond"/> in one second the rest are
/// dropped, and a line says how many once the plugin stops.
/// </summary>
internal sealed class PluginLogger(PluginInfo plugin, PluginLog log) : IPluginLogger
{
    public const int MaxLinesPerSecond = 50;

    /// <summary>A longer message is cut, so one line can't be enormous.</summary>
    public const int MaxMessageLength = 4000;

    private readonly object _gate = new();
    private long _windowStartTicks;
    private int _linesInWindow;
    private int _dropped;

    public void Info(string message) => Write(LogLevel.Info, message, null);

    public void Warning(string message) => Write(LogLevel.Warning, message, null);

    public void Error(string message, Exception? exception = null) => Write(LogLevel.Error, message, exception);

    private void Write(LogLevel level, string? message, Exception? error)
    {
        try
        {
            var report = 0;
            lock (_gate)
            {
                var now = Environment.TickCount64;
                if (now - _windowStartTicks >= 1000)
                {
                    // A new second. Say what the last one lost, if it lost anything.
                    report = _dropped;
                    _dropped = 0;
                    _linesInWindow = 0;
                    _windowStartTicks = now;
                }

                if (_linesInWindow >= MaxLinesPerSecond)
                {
                    _dropped++;
                    return;
                }

                _linesInWindow++;
            }

            if (report > 0)
                log.FromPlugin(plugin, LogLevel.Warning, $"{report} log line(s) were dropped: more than {MaxLinesPerSecond} a second.", null);

            if (string.IsNullOrWhiteSpace(message))
                return;

            if (message.Length > MaxMessageLength)
                message = message[..(MaxMessageLength - 1)] + "…";

            log.FromPlugin(plugin, level, message, error);
        }
        catch (Exception)
        {
            // Logging is never allowed to hurt the plugin that called it.
        }
    }
}
