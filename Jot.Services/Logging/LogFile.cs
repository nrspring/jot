using System.Text;

namespace Jot.Services.Logging;

internal enum LogLevel
{
    Info,
    Warning,
    Error,
}

/// <summary>
/// Appends lines to one log file: a timestamp, a level, and the message, with an exception's stack trace under it.
/// The file is rolled to <c>name.log.1</c> at 1 MB. Best effort: a log that can't be written never gets in the way of
/// Jot, so every failure to write is swallowed.
/// </summary>
internal sealed class LogFile(Func<string> filePath)
{
    private const long MaxBytes = 1024 * 1024;

    private readonly object _gate = new();

    /// <summary>The file lines are written to now. It follows the log folder, which can move.</summary>
    public string FilePath => filePath();

    public void Write(LogLevel level, string message, Exception? error = null)
    {
        var label = level switch { LogLevel.Warning => "WARN ", LogLevel.Error => "ERROR", _ => "INFO " };
        var text = new StringBuilder()
            .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
            .Append("  ")
            .Append(label)
            .Append("  ")
            .Append(message.ReplaceLineEndings(" "))
            .AppendLine();
        if (error is not null)
        {
            foreach (var line in error.ToString().Split(["\r\n", "\n"], StringSplitOptions.None))
                text.Append("    ").AppendLine(line);
        }

        try
        {
            var path = FilePath;
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Move(path, path + ".1", overwrite: true);

                File.AppendAllText(path, text.ToString());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Nowhere to write it. Not worth interrupting anyone for.
        }
    }
}
