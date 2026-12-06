namespace Jot.Plugins;

/// <summary>
/// A plugin's way to write to Jot's log, <c>plugins.log</c> in the logs folder. Each line is marked with the plugin's
/// name and where it is, so lines from different plugins can be told apart. Safe to call from any thread, and never
/// throws.
/// <para>
/// Don't log what a note says, or anything private: the logs folder sits in the notes folder, so it may be synced or
/// shared with the notes. A plugin that logs a great deal is cut off for the rest of that second and a line says how
/// much was dropped, so one plugin can't fill the log.
/// </para>
/// </summary>
public interface IPluginLogger
{
    /// <summary>Something that happened.</summary>
    void Info(string message);

    /// <summary>Something that didn't work, or looks wrong, but that the plugin carried on from.</summary>
    void Warning(string message);

    /// <summary>Something that went wrong, with the exception if there was one (its stack trace is written too).</summary>
    void Error(string message, Exception? exception = null);
}
