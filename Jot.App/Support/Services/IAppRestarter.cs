namespace Jot.App.Support.Services;

/// <summary>
/// Restarts Jot so a folder a running plugin has locked can be removed. The old copy closes the way Jot always closes,
/// and a new copy waits for it to be gone before it does anything.
/// </summary>
public interface IAppRestarter
{
    /// <summary>True from <see cref="Request"/> until the restart was started or cancelled.</summary>
    bool IsRequested { get; }

    /// <summary>
    /// Asks the main window to close, as if the user had closed it: the open page gets its chance to save and the plugins
    /// are told Jot is closing. Once that is going ahead, <see cref="StartNewCopyIfRequested"/> starts the new copy. False if
    /// there is no main window to close. Call on the UI thread.
    /// </summary>
    bool Request();

    /// <summary>
    /// The close was held back (a page couldn't save), so there is no restart: the request is dropped, and so are the
    /// removals that were waiting for it, so nothing is deleted. Does nothing if no restart was asked for.
    /// </summary>
    void Cancel();

    /// <summary>
    /// Called by the main window once it is going to close. If a restart was asked for, starts the new copy, which waits
    /// for this one to exit. If it can't be started Jot still closes, and the waiting removals happen at the next launch.
    /// </summary>
    void StartNewCopyIfRequested();

    /// <summary>
    /// For a copy started by a restart (it was given <c>--wait-for-exit &lt;process id&gt;</c>): waits, up to 15 seconds, for the
    /// copy that started it to be gone, so none of its files are locked. Returns at once for a copy started any other way.
    /// </summary>
    Task WaitForPreviousCopyAsync();
}

/// <summary>Starts a new copy of Jot. Apart from <see cref="IAppRestarter"/> so a test can watch instead of really starting one.</summary>
public interface ISelfLauncher
{
    /// <summary>Starts Jot again, telling it to wait for the process <paramref name="waitForProcessId"/>. False if it couldn't be started.</summary>
    bool Start(int waitForProcessId);
}
