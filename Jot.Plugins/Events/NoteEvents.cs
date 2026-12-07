namespace Jot.Plugins;

// A "note" here is any file of a project that the user works with in Jot: a Markdown note, but also an imported
// picture or PDF. Paths are relative to the project folder unless the name says Full.

/// <summary>A note.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">The note, relative to the project folder.</param>
/// <param name="FullPath">The note's full path.</param>
public record NoteArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath)
    : ProjectArgs(ProjectName, ProjectPath);

/// <summary>Where a new note is coming from.</summary>
public enum NoteSource
{
    /// <summary>Made in Jot with New note.</summary>
    Created,

    /// <summary>A file brought into the project, by dragging it in or importing it.</summary>
    Imported,

    /// <summary>A new, empty file of a kind a file type plugin offers, such as a workbook. <c>Title</c> is what the user typed.</summary>
    FileType,
}

/// <summary>A note about to be made.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="ParentRelativePath">The folder it will go in, relative to the project folder. Empty for the project folder itself.</param>
/// <param name="Title">What the user typed. For an import, the file's name.</param>
/// <param name="Source">Whether it is a new note, an imported file, or a new file of a plugin's kind.</param>
public sealed record NoteCreatingArgs(string ProjectName, string ProjectPath, string ParentRelativePath, string Title, NoteSource Source)
    : ProjectArgs(ProjectName, ProjectPath);

/// <summary>A note about to be written.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">The note, relative to the project folder.</param>
/// <param name="FullPath">The note's full path.</param>
/// <param name="IsAutosave">True if Jot is saving by itself, false if the user asked or is leaving the note.</param>
public sealed record NoteSavingArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath, bool IsAutosave)
    : NoteArgs(ProjectName, ProjectPath, RelativePath, FullPath);

/// <summary>A note about to be given a new title. The file keeps its name; its first heading changes.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">The note, relative to the project folder.</param>
/// <param name="FullPath">The note's full path.</param>
/// <param name="OldTitle">The title it has now.</param>
/// <param name="NewTitle">The title the user typed.</param>
public sealed record NoteRenamingArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath, string OldTitle, string NewTitle)
    : NoteArgs(ProjectName, ProjectPath, RelativePath, FullPath);

/// <summary>A note that has been given a new title. The file keeps its name and place.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">The note, relative to the project folder.</param>
/// <param name="FullPath">The note's full path.</param>
/// <param name="OldTitle">The title it had.</param>
/// <param name="NewTitle">The title it has now.</param>
public sealed record NoteRenamedArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath, string OldTitle, string NewTitle)
    : NoteArgs(ProjectName, ProjectPath, RelativePath, FullPath);

/// <summary>A note or folder about to be moved to another folder, or a folder about to be renamed.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">What is being moved, as it is now.</param>
/// <param name="FullPath">Its full path as it is now.</param>
/// <param name="TargetFolderRelativePath">The folder it is going to, relative to the project folder. Empty for the project folder itself. For a rename, the folder it is already in.</param>
public sealed record NoteMovingArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath, string TargetFolderRelativePath)
    : NoteArgs(ProjectName, ProjectPath, RelativePath, FullPath);

/// <summary>A note or folder that has been moved, or a folder that has been renamed.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">Its new path.</param>
/// <param name="FullPath">Its new full path.</param>
/// <param name="OldRelativePath">Where it was.</param>
public sealed record NoteMovedArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath, string OldRelativePath)
    : NoteArgs(ProjectName, ProjectPath, RelativePath, FullPath);
