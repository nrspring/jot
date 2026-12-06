namespace Jot.Plugins;

/// <summary>A project. The base of every event argument that happens inside one.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
public record ProjectArgs(string ProjectName, string ProjectPath);

/// <summary>A project that has been renamed. <see cref="ProjectArgs.ProjectName"/> is the new name.</summary>
/// <param name="ProjectName">The new display name.</param>
/// <param name="ProjectPath">The project folder's full path. Renaming changes the display name, not the folder.</param>
/// <param name="OldProjectName">The display name it had.</param>
public sealed record ProjectRenamedArgs(string ProjectName, string ProjectPath, string OldProjectName)
    : ProjectArgs(ProjectName, ProjectPath);

/// <summary>A project about to be made.</summary>
/// <param name="DisplayName">The name the user typed.</param>
public sealed record ProjectCreatingArgs(string DisplayName);

/// <summary>A project about to be renamed.</summary>
/// <param name="ProjectName">The display name it has now.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="NewName">The name the user typed.</param>
public sealed record ProjectRenamingArgs(string ProjectName, string ProjectPath, string NewName)
    : ProjectArgs(ProjectName, ProjectPath);
