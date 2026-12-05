namespace Jot.App.Support.Constants;

/// <summary>Messages of Jot's own, alongside NRS's MessageConstants.</summary>
public static class AppMessageConstants
{
    /// <summary>
    /// The settings were replaced by an import. Pages built from settings (such as the project list) are
    /// rebuilt, since the notes folder may have changed.
    /// </summary>
    public const string SETTINGS_IMPORTED = "SettingsImported";
}

/// <summary>Where to go on a <c>NAVIGATE_TO_PAGE</c> message, and optionally a message for the page once it is showing.</summary>
public record PageNavigation(string PageName, string? Message = null, object? Data = null);
