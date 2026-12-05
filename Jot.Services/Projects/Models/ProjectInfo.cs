namespace Jot.Services.Projects.Models;

/// <summary>A project: a subfolder of the notes folder.</summary>
/// <param name="LastModified">When the folder itself last changed (an entry in it added, removed or renamed).</param>
public record ProjectInfo(string Name, string Path, DateTime LastModified);
