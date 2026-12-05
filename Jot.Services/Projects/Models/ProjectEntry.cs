namespace Jot.Services.Projects.Models;

/// <summary>A folder or file inside a project.</summary>
/// <param name="Name">The file or folder name as it is on disk.</param>
/// <param name="DisplayName">What to show: for a folder, the name from its settings file when it has one; otherwise the same as <paramref name="Name"/>.</param>
/// <param name="RelativePath">Where it is, relative to the project folder.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="LastModified">When it last changed.</param>
/// <param name="Size">A file's size in bytes. Zero for a folder.</param>
/// <param name="HasChildren">For a folder: whether it holds any folders or files, so a tree knows to offer an expander.</param>
public record ProjectEntry(string Name, string DisplayName, string RelativePath, bool IsFolder, DateTime LastModified, long Size, bool HasChildren);

/// <summary>A file's text, or why it can't be shown.</summary>
public record FileContent(string? Text, string? Error = null);

/// <summary>What is directly inside a folder of a project, or why it couldn't be read.</summary>
public record FolderListing(IReadOnlyList<ProjectEntry> Entries, string? Error = null);
