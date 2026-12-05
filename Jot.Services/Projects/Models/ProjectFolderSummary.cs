namespace Jot.Services.Projects.Models;

/// <summary>What is in a folder that might become the notes folder.</summary>
/// <param name="Total">How many subfolders Jot would treat as projects.</param>
/// <param name="Unregistered">How many of those have no settings file yet, so Jot would add one.</param>
public record ProjectFolderSummary(int Total, int Unregistered);
