using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Jot.Services.Logging;

namespace Jot.App.Support.Services;

public sealed class AppRestarter(IPluginRemovals removals, ISelfLauncher launcher, IAppLog log) : IAppRestarter
{
    /// <summary>The flag a restarted copy is given, followed by the process id of the copy that is closing.</summary>
    public const string WaitFlag = "--wait-for-exit";

    /// <summary>How long a restarted copy waits for the old one to be gone.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(15);

    public bool IsRequested { get; private set; }

    /// <summary>The window to close. The application's main window unless a test says otherwise.</summary>
    public Func<Window?> MainWindow { get; set; } =
        () => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    /// <summary>What Jot was started with. The command line unless a test says otherwise.</summary>
    public Func<IReadOnlyList<string>> CommandLine { get; set; } = () => Environment.GetCommandLineArgs();

    public bool Request()
    {
        if (MainWindow() is not { } window)
            return false;

        IsRequested = true;
        log.Info("Restarting Jot to remove plugin folders that are in use.");
        window.Close();
        return true;
    }

    public void Cancel()
    {
        if (!IsRequested)
            return;

        IsRequested = false;
        removals.DropPending();
        log.Info("The restart was cancelled because Jot couldn't close. Nothing was removed.");
    }

    public void StartNewCopyIfRequested()
    {
        if (!IsRequested)
            return;

        IsRequested = false;
        if (launcher.Start(Environment.ProcessId))
            return;

        // The list of removals is already written, so the next launch does them.
        log.Warning("Jot couldn't start a new copy of itself. Closing anyway: the plugin folders will be removed the next time Jot is started.");
    }

    public async Task WaitForPreviousCopyAsync()
    {
        var args = CommandLine();
        var at = -1;
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], WaitFlag, StringComparison.Ordinal))
            {
                at = i;
                break;
            }
        }

        if (at < 0 || !int.TryParse(args[at + 1], out var id) || id <= 0)
            return;

        try
        {
            using var previous = Process.GetProcessById(id);
            using var limit = new CancellationTokenSource(WaitLimit);
            await previous.WaitForExitAsync(limit.Token);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
        catch (OperationCanceledException)
        {
            log.Warning($"The previous copy of Jot (process {id}) was still running after {WaitLimit.TotalSeconds:0} seconds. Going on anyway; a plugin folder it has open may not be removable.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            log.Info($"Couldn't wait for the previous copy of Jot (process {id}): {ex.Message}");
        }
    }
}

public sealed class SelfLauncher(IAppLog log) : ISelfLauncher
{
    public bool Start(int waitForProcessId)
    {
        try
        {
            if (Environment.ProcessPath is not { Length: > 0 } path)
                return false;

            var info = new ProcessStartInfo(path) { UseShellExecute = false };

            // Started as "dotnet Jot.App.dll": the new copy needs the DLL too.
            if (string.Equals(Path.GetFileNameWithoutExtension(path), "dotnet", StringComparison.OrdinalIgnoreCase)
                && Assembly.GetEntryAssembly()?.Location is { Length: > 0 } entry)
                info.ArgumentList.Add(entry);

            info.ArgumentList.Add(AppRestarter.WaitFlag);
            info.ArgumentList.Add(waitForProcessId.ToString());
            Process.Start(info)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or NotSupportedException)
        {
            log.Warning("Couldn't start a new copy of Jot: " + ex.Message);
            return false;
        }
    }
}
