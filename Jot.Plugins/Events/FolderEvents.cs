namespace Jot.Plugins;

/// <summary>A folder inside a project.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="RelativePath">The folder, relative to the project folder. Empty for the project folder itself.</param>
/// <param name="FullPath">The folder's full path.</param>
public sealed record FolderArgs(string ProjectName, string ProjectPath, string RelativePath, string FullPath)
    : ProjectArgs(ProjectName, ProjectPath);

/// <summary>A folder about to be made.</summary>
/// <param name="ProjectName">The project's display name.</param>
/// <param name="ProjectPath">The project folder's full path.</param>
/// <param name="ParentRelativePath">The folder it will go in, relative to the project folder. Empty for the project folder itself.</param>
/// <param name="DisplayName">The name the user typed.</param>
public sealed record FolderCreatingArgs(string ProjectName, string ProjectPath, string ParentRelativePath, string DisplayName)
    : ProjectArgs(ProjectName, ProjectPath);
