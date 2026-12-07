namespace Jot.Services.Projects.Models;

/// <summary>A folder or file inside a project.</summary>
/// <param name="Name">The file or folder name as it is on disk.</param>
/// <param name="DisplayName">What to show: for a folder, the name from its settings file when it has one; for a note, its heading, or its file name without the <c>.md</c>; otherwise the same as <paramref name="Name"/>.</param>
/// <param name="RelativePath">Where it is, relative to the project folder.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="LastModified">When it last changed.</param>
/// <param name="Size">A file's size in bytes. Zero for a folder.</param>
/// <param name="HasChildren">For a folder: whether it holds any folders or files, so a tree knows to offer an expander.</param>
/// <param name="IsStarred">For a file: whether the user starred it, which lists it first in its folder.</param>
public record ProjectEntry(string Name, string DisplayName, string RelativePath, bool IsFolder, DateTime LastModified, long Size, bool HasChildren, bool IsStarred = false);

/// <summary>A file's text, or why it can't be shown.</summary>
/// <param name="Text">The file's text, or null when it couldn't be read.</param>
/// <param name="Error">Why it couldn't be read.</param>
/// <param name="LastWriteUtc">When the file was last changed, to notice later if something else changed it.</param>
public record FileContent(string? Text, string? Error = null, DateTime LastWriteUtc = default);

/// <summary>A file's bytes, or why they can't be read.</summary>
public record FileBytes(byte[]? Data, string? Error = null);

/// <summary>The outcome of copying a file out of the project.</summary>
/// <param name="Reason">Why it wasn't copied.</param>
/// <param name="SavedPath">Where the copy is. It has the file's name, or the name with a number added if that was taken.</param>
public record FileCopyResult(bool Succeeded, string? Reason = null, string? SavedPath = null);

/// <summary>The outcome of saving a file.</summary>
/// <param name="Reason">Why it wasn't saved.</param>
/// <param name="Conflict">True when it wasn't saved because the file was changed by something else since it was read.</param>
/// <param name="LastWriteUtc">When the file was last changed, which for a save is now.</param>
public record FileSaveResult(bool Succeeded, string? Reason = null, bool Conflict = false, DateTime LastWriteUtc = default);

/// <summary>The outcome of saving a pasted picture.</summary>
/// <param name="Reason">Why it wasn't saved.</param>
/// <param name="RelativeLink">Where the picture is, relative to the note's folder and written with forward slashes, ready for a Markdown link.</param>
public record ImageSaveResult(bool Succeeded, string? Reason = null, string? RelativeLink = null);

/// <summary>What deleting a file or folder would take with it.</summary>
/// <param name="Problem">Why it can't be deleted, or null when it can.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Files">For a folder: how many files it holds, however deep, not counting notes' pictures.</param>
/// <param name="Folders">For a folder: how many folders are inside it.</param>
/// <param name="AssetsFolder">For a note: the name of its pictures folder, which goes with it. Null when it has none.</param>
/// <param name="Pictures">How many files are in the pictures folders that go.</param>
/// <param name="ToRecycleBin">True when it can be got back from the Recycle Bin.</param>
public record DeletePreview(string? Problem, bool IsFolder = false, int Files = 0, int Folders = 0, string? AssetsFolder = null, int Pictures = 0, bool ToRecycleBin = false);

/// <summary>What is directly inside a folder of a project, or why it couldn't be read.</summary>
public record FolderListing(IReadOnlyList<ProjectEntry> Entries, string? Error = null);
