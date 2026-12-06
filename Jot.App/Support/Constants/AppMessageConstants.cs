namespace Jot.App.Support.Constants;

/// <summary>Messages of Jot's own, alongside Jot.Mvvm's MessageConstants.</summary>
public static class AppMessageConstants
{
    /// <summary>
    /// The settings were replaced by an import, or the notes folder was repointed. Pages built from settings
    /// (such as the project list) are rebuilt, since the notes folder may have changed.
    /// </summary>
    public const string SETTINGS_CHANGED = "SettingsChanged";

    /// <summary>A project was chosen on the Projects page. The data is its <c>ProjectInfo</c>.</summary>
    public const string OPEN_PROJECT = "OpenProject";

    /// <summary>The open project was given a new name. The data is its updated <c>ProjectInfo</c>.</summary>
    public const string PROJECT_RENAMED = "ProjectRenamed";
}

/// <summary>Where to go on a <c>NAVIGATE_TO_PAGE</c> message, and optionally a message for the page once it is showing.</summary>
public record PageNavigation(string PageName, string? Message = null, object? Data = null);
