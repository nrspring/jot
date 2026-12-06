namespace Jot.Services.Logging;

internal sealed class AppLog : IAppLog
{
    private readonly LogFolder _folder;
    private readonly LogFile _file;

    public AppLog(LogFolder folder)
    {
        _folder = folder;
        _file = new LogFile(() => FilePath);
    }

    public string FilePath => Path.Combine(_folder.Path, "jot.log");

    public void Info(string message) => _file.Write(LogLevel.Info, message);

    public void Warning(string message) => _file.Write(LogLevel.Warning, message);

    public void Error(string message, Exception? exception = null) => _file.Write(LogLevel.Error, message, exception);
}
