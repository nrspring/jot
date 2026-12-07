using Avalonia.Threading;
using Jot.Services.Logging;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Support.Services;

/// <summary>Cleans up unused pictures by itself: a minute after Jot opens, and every hour from then on.</summary>
public class PictureCleanupSchedule(ISettingsService settingsService, IProjectService projectService, IAppLog log)
{
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Between = TimeSpan.FromHours(1);

    /// <summary>A picture added more recently than this is left alone.</summary>
    private static readonly TimeSpan MinimumAge = TimeSpan.FromHours(1);

    /// <summary>How long a picture stays in a project's trash before it is deleted for good.</summary>
    private static readonly TimeSpan KeptInTrash = TimeSpan.FromDays(30);

    private DispatcherTimer? _timer;
    private Func<IReadOnlyList<string>> _openTexts = () => [];
    private bool _running;

    /// <summary>Starts the clock. Calling it again changes nothing.</summary>
    /// <param name="openTexts">Gives the text of the notes that are open, saved or not. Asked on the UI thread.</param>
    public void Start(Func<IReadOnlyList<string>> openTexts)
    {
        _openTexts = openTexts;
        if (_timer is not null)
            return;

        _timer = new DispatcherTimer { Interval = FirstRun };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = Between;
            await RunAsync();
        };
        _timer.Start();
    }

    /// <summary>One clean-up of every project, away from the UI thread. What it did goes to the log.</summary>
    public async Task RunAsync()
    {
        if (_running || !settingsService.HasUsableNotesRoot)
            return;

        _running = true;
        try
        {
            // Read each time: the notes folder can be changed, and projects come and go.
            var root = settingsService.NotesRoot!;
            var projects = projectService.GetProjects().Select(x => x.Path).ToList();
            var openTexts = _openTexts();

            var result = await Task.Run(() => PictureCleanup.Run(root, projects, openTexts, MinimumAge, KeptInTrash));

            foreach (var picture in result.Moved)
                log.Info($"Moved a picture nothing uses to the project's {PictureCleanup.TrashFolderName} folder: {picture}");

            foreach (var picture in result.Restored)
                log.Info($"Put back a picture that is used again: {picture}");

            foreach (var file in result.Deleted)
                log.Info($"Deleted a file that had been in the trash for {KeptInTrash.Days} days: {file}");

            if (result.Problem is { } problem)
                log.Warning($"Cleaning up unused pictures: {problem}");
        }
        catch (Exception ex)
        {
            // Housekeeping must never bring Jot down.
            log.Error("Jot couldn't clean up unused pictures.", ex);
        }
        finally
        {
            _running = false;
        }
    }
}
