namespace Jot.Services.Projects.Models;

/// <summary>A project: a subfolder of the notes folder.</summary>
/// <param name="Name">The display name: from the project's settings file, or the folder name if it has none.</param>
/// <param name="FolderName">The folder's own name.</param>
/// <param name="Path">The folder's full path.</param>
/// <param name="LastModified">The newest change among what is directly inside the folder, not counting Jot's own settings file.</param>
/// <param name="IsRegistered">True once the folder has a settings file. A folder made outside Jot is not registered until it is added.</param>
public record ProjectInfo(string Name, string FolderName, string Path, DateTime LastModified, bool IsRegistered);
