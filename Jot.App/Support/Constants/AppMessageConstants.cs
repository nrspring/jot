namespace Jot.App.Support.Constants;

/// <summary>Messages of Jot's own, alongside Jot.Mvvm's MessageConstants.</summary>
public static class AppMessageConstants
{
    /// <summary>
    /// The settings were replaced by an import, or the notes folder was repointed. Pages built from settings
    /// (such as the project list) are rebuilt, since the notes folder may have changed.
    /// </summary>
    public const string SETTINGS_CHANGED = "SettingsChanged";

    /// <summary>A project was chosen from the list in a new tab. The data is its <c>ProjectInfo</c>.</summary>
    public const string OPEN_PROJECT = "OpenProject";

    /// <summary>From a list of projects: open what a search found. The data is a SearchOpenRequest.</summary>
    public const string OPEN_SEARCH_RESULT = "OpenSearchResult";

    /// <summary>An open project was given a new name. The data is its updated <c>ProjectInfo</c>.</summary>
    public const string PROJECT_RENAMED = "ProjectRenamed";

    /// <summary>A project page wants one of its files in a tab of its own. The data is the file's path relative to the project.</summary>
    public const string OPEN_IN_NEW_TAB = "OpenInNewTab";

    /// <summary>The user has confirmed a delete on a project page. The data is the path, relative to the project.</summary>
    public const string DELETE_ITEMS = "DeleteItems";

    /// <summary>A project page wants one of its folders renamed. The data is a <c>FolderRenameRequest</c>.</summary>
    public const string RENAME_FOLDER = "RenameFolder";

    /// <summary>A project page wants one of its files renamed. The data is a <c>FileRenameRequest</c>.</summary>
    public const string RENAME_FILE = "RenameFile";

    /// <summary>A project page has moved files or folders. The data is a list of <c>MovedItem</c>.</summary>
    public const string ITEMS_MOVED = "ItemsMoved";
}

/// <summary>Where to go on a <c>NAVIGATE_TO_PAGE</c> message, and optionally a message for the page once it is showing.</summary>
public record PageNavigation(string PageName, string? Message = null, object? Data = null);

/// <summary>The folder to rename on a <c>RENAME_FOLDER</c> message, relative to the project, and the name the user typed.</summary>
public record FolderRenameRequest(string RelativePath, string NewName);

/// <summary>A file to rename, as asked by a <c>RENAME_FILE</c> message: where it is, relative to the project, and the name the user typed.</summary>
public record FileRenameRequest(string RelativePath, string NewName);

/// <summary>A file or folder moved, as told by an <c>ITEMS_MOVED</c> message. Both paths are relative to the project.</summary>
public record MovedItem(string OldPath, string NewPath);
