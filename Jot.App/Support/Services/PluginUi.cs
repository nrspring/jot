using Avalonia.Controls.Notifications;
using Avalonia.Threading;
using Jot.App.Sections.Project;
using Jot.Services.Plugins.Interfaces;

namespace Jot.App.Support.Services;

/// <summary>
/// What plugins can ask of the window: a message, and a fresh look at the open projects. Everything is moved to the UI
/// thread, and nothing a plugin asks can throw there, because it would take the whole app down.
/// </summary>
public sealed class PluginUi(INotificationManager notifications) : IPluginUi
{
    /// <summary>The pages of the projects open in tabs. Only touched on the UI thread.</summary>
    private readonly List<ProjectViewModel> _projectPages = [];

    /// <summary>Remembers a project's page while it is open, so it can be refreshed. Call on the UI thread.</summary>
    public void Attach(ProjectViewModel projectPage) => _projectPages.Add(projectPage);

    /// <summary>Forgets a project's page that has been closed. Call on the UI thread.</summary>
    public void Detach(ProjectViewModel projectPage) => _projectPages.Remove(projectPage);

    public void ShowMessage(string pluginName, string message) =>
        OnUiThread(() => notifications.Show(new Notification(pluginName, message, NotificationType.Information)));

    public void RefreshProject() => OnUiThread(() =>
    {
        foreach (var page in _projectPages.ToList())
            page.RefreshAfterOutsideChange();
    });

    public void RefreshFolder(string fullPath) => OnUiThread(() =>
    {
        // The whole tree is read again, keeping what is open and selected, so the folder only has to be one of the project's.
        foreach (var page in _projectPages.Where(x => IsInside(x.Project.Path, fullPath)).ToList())
            page.RefreshAfterOutsideChange();
    });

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
