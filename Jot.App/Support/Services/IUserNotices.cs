using Avalonia.Controls.Notifications;

namespace Jot.App.Support.Services;

/// <summary>Short messages to the user from the app itself, as notifications in the main window.</summary>
public interface IUserNotices
{
    /// <summary>Shows a warning. Call on the UI thread.</summary>
    void Warn(string title, string message);
}

public sealed class UserNotices(INotificationManager notifications) : IUserNotices
{
    public void Warn(string title, string message) =>
        notifications.Show(new Notification(title, message, NotificationType.Warning));
}
