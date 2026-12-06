using Avalonia.Controls.Notifications;
using Avalonia.Threading;
using Jot.App.Sections.Project;
using Jot.Services.Plugins.Interfaces;

namespace Jot.App.Support.Services;

/// <summary>
/// What plugins can ask of the window: a message, and a fresh look at the open project. Everything is moved to the UI
/// thread, and nothing a plugin asks can throw there, because it would take the whole app down.
/// </summary>
public sealed class PluginUi(INotificationManager notifications, IProjectSelection selection) : IPluginUi
{
    private volatile ProjectViewModel? _projectPage;

    /// <summary>Remembers the Project page as it is built. A new one is built for each project, so the latest is the one to refresh.</summary>
    public void Attach(ProjectViewModel projectPage) => _projectPage = projectPage;

    public void ShowMessage(string pluginName, string message) =>
        OnUiThread(() => notifications.Show(new Notification(pluginName, message, NotificationType.Information)));

    public void RefreshProject() => OnUiThread(() => OpenProjectPage()?.RefreshAfterOutsideChange());

    public void RefreshFolder(string fullPath) => OnUiThread(() =>
    {
        // The whole tree is read again, keeping what is open and selected, so the folder only has to be one of the project's.
        if (OpenProjectPage() is { } page && IsInside(page.Project.Path, fullPath))
            page.RefreshAfterOutsideChange();
    });

    /// <summary>The Project page, if its project is the one that is open. Between choosing a project and its page being built it may still be the last one's.</summary>
    private ProjectViewModel? OpenProjectPage() =>
        _projectPage is { } page && selection.Current is { } current
            && string.Equals(current.Path, page.Project.Path, StringComparison.OrdinalIgnoreCase)
            ? page
            : null;

    private static bool IsInside(string projectPath, string fullPath)
    {
        var relative = Path.GetRelativePath(projectPath, fullPath);
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar) && !Path.IsPathRooted(relative);
    }

    private static void OnUiThread(Action action) => Dispatcher.UIThread.Post(() =>
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            // A plugin asked for something that couldn't be done. Not worth losing the user's session over.
        }
    });
}
