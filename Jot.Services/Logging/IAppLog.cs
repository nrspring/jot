namespace Jot.Services.Logging;

/// <summary>
/// Jot's own log, <c>jot.log</c> in the logs folder: what the app did and what went wrong. Safe to call from any
/// thread, and never throws. Lines name projects and notes by their paths, and never include what a note says.
/// </summary>
public interface IAppLog
{
    /// <summary>The file lines are written to now. It moves with the logs folder if the notes folder is changed.</summary>
    string FilePath { get; }

    /// <summary>Something that happened.</summary>
    void Info(string message);

    /// <summary>Something that didn't work, or looks wrong, but that Jot carried on from.</summary>
    void Warning(string message);

    /// <summary>Something that went wrong, with the exception if there was one.</summary>
    void Error(string message, Exception? exception = null);
}
