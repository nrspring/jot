using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Notifications;
using Jot.App.Sections.PluginApproval;
using Jot.Services.Plugins.Models;

namespace Jot.App.Support.Services;

public sealed class PluginApprovalPrompt(IPluginFolderRemover remover, INotificationManager notifications) : IPluginApprovalPrompt
{
    public Task<PluginApprovalResult> AskAsync(IReadOnlyList<PluginCandidate> pending, string? notesFolder)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        return PluginApprovalWindow.AskAsync(new PluginApprovalViewModel(pending, notesFolder, remover), owner);
    }

    public void TellNotSaved() =>
        notifications.Show(new Notification(
            "Jot couldn't remember your choice",
            "The plugins you allowed will run this time, but Jot couldn't save that, so it will ask again next time it starts.",
            NotificationType.Warning));
}
