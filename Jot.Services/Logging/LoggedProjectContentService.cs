using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Logging;

/// <summary>
/// Wraps the project content service and writes what it does to the app log: notes and folders made, saved, renamed,
/// moved, imported and deleted, and each thing that didn't work and why. Lines start with the project's folder name and give
/// paths from the project, never what a note says. Reading is only logged when it fails.
/// </summary>
internal sealed class LoggedProjectContentService(IProjectContentService inner, IAppLog log) : IProjectContentService
{
    public FolderListing List(string projectPath, string relativePath)
    {
        var result = Guard(projectPath, $"list {Place(relativePath)}", () => inner.List(projectPath, relativePath));
        if (result.Error is not null)
            log.Warning($"{Tag(projectPath)} Couldn't list {Place(relativePath)}: {result.Error}");
        return result;
    }

    // Asked after each save, and a miss isn't an error, so nothing is logged.
    public ProjectEntry? Describe(string projectPath, string relativePath) => inner.Describe(projectPath, relativePath);

    // Asked every few seconds, so nothing is logged.
    public string? Stamp(string projectPath, string relativePath) => inner.Stamp(projectPath, relativePath);

    public OperationResult CreateFolder(string projectPath, string parentRelativePath, string displayName) =>
        Operation(projectPath, $"create folder \"{displayName}\" in {Place(parentRelativePath)}",
            $"Created folder \"{displayName}\" in {Place(parentRelativePath)}", () => inner.CreateFolder(projectPath, parentRelativePath, displayName));

    public FileContent ReadFile(string projectPath, string relativePath)
    {
        var result = Guard(projectPath, $"read {relativePath}", () => inner.ReadFile(projectPath, relativePath));
        if (result.Error is not null)
            log.Warning($"{Tag(projectPath)} Couldn't read {relativePath}: {result.Error}");
        return result;
    }

    public FileBytes ReadBytes(string projectPath, string relativePath)
    {
        var result = Guard(projectPath, $"read {relativePath}", () => inner.ReadBytes(projectPath, relativePath));
        if (result.Error is not null)
            log.Warning($"{Tag(projectPath)} Couldn't read {relativePath}: {result.Error}");
        return result;
    }

    public FileCopyResult CopyOut(string projectPath, string relativePath, string destinationFolder)
    {
        var result = Guard(projectPath, $"copy {relativePath} out", () => inner.CopyOut(projectPath, relativePath, destinationFolder));
        Report(projectPath, result.Succeeded, $"copy {relativePath} out to {destinationFolder}", $"Copied {relativePath} out to {destinationFolder}", result.Reason);
        return result;
    }

    public FileCopyResult CopyIntoNewFolder(string projectPath, string relativePath)
    {
        var attempt = $"copy {relativePath} into a new folder";
        var result = Guard(projectPath, attempt, () => inner.CopyIntoNewFolder(projectPath, relativePath));
        Report(projectPath, result.Succeeded, attempt, $"Copied {relativePath} into a new folder", result.Reason);
        return result;
    }

    public FileCopyResult Import(string projectPath, string targetFolderRelativePath, string sourcePath)
    {
        var name = Path.GetFileName(sourcePath);
        var result = Guard(projectPath, $"import {name}", () => inner.Import(projectPath, targetFolderRelativePath, sourcePath));
        Report(projectPath, result.Succeeded, $"import {name} into {Place(targetFolderRelativePath)}", $"Imported {name} into {Place(targetFolderRelativePath)}", result.Reason);
        return result;
    }

    public FileSaveResult WriteFile(string projectPath, string relativePath, string text, DateTime? expectedLastWriteUtc)
    {
        var result = Guard(projectPath, $"save {relativePath}", () => inner.WriteFile(projectPath, relativePath, text, expectedLastWriteUtc));
        if (result.Succeeded)
            log.Info($"{Tag(projectPath)} Saved {relativePath}");
        else if (result.Conflict)
            log.Warning($"{Tag(projectPath)} Didn't save {relativePath}: it was changed by something else since it was opened.");
        else
            log.Warning($"{Tag(projectPath)} Couldn't save {relativePath}: {result.Reason}");
        return result;
    }

    public ImageSaveResult SaveImage(string projectPath, string documentRelativePath, byte[] picture, string? name = null)
    {
        var result = Guard(projectPath, $"save a picture for {documentRelativePath}", () => inner.SaveImage(projectPath, documentRelativePath, picture, name));
        Report(projectPath, result.Succeeded, $"save a picture for {documentRelativePath}",
            $"Saved a picture for {documentRelativePath} as {result.RelativeLink}", result.Reason);
        return result;
    }

    public FileCopyResult SaveAttachment(string projectPath, string documentRelativePath, string sourcePath)
    {
        var name = Path.GetFileName(sourcePath);
        var result = Guard(projectPath, $"attach {name} to {documentRelativePath}", () => inner.SaveAttachment(projectPath, documentRelativePath, sourcePath));
        Report(projectPath, result.Succeeded, $"attach {name} to {documentRelativePath}", $"Attached {name} to {documentRelativePath}", result.Reason);
        return result;
    }

    public OperationResult CreateNote(string projectPath, string parentRelativePath, string title) =>
        Operation(projectPath, $"create note \"{title}\" in {Place(parentRelativePath)}",
            $"Created note \"{title}\" in {Place(parentRelativePath)}", () => inner.CreateNote(projectPath, parentRelativePath, title));

    public OperationResult CreateFile(string projectPath, string parentRelativePath, string title, string extension, byte[] content) =>
        Operation(projectPath, $"create file \"{title}\"{extension} in {Place(parentRelativePath)}",
            $"Created file \"{title}\"{extension} in {Place(parentRelativePath)}", () => inner.CreateFile(projectPath, parentRelativePath, title, extension, content));

    public OperationResult RenameNote(string projectPath, string relativePath, string newTitle) =>
        Operation(projectPath, $"rename {relativePath} to \"{newTitle}\"",
            $"Renamed {relativePath} to \"{newTitle}\"", () => inner.RenameNote(projectPath, relativePath, newTitle));

    public OperationResult SetStarred(string projectPath, string relativePath, bool starred) =>
        Operation(projectPath, $"{(starred ? "star" : "unstar")} {relativePath}",
            $"{(starred ? "Starred" : "Unstarred")} {relativePath}", () => inner.SetStarred(projectPath, relativePath, starred));

    // Asked whenever a project's empty page is shown, and a miss isn't an error, so nothing is logged.
    public IReadOnlyList<ProjectEntry> StarredFiles(string projectPath) => inner.StarredFiles(projectPath);

    public OperationResult RenameFolder(string projectPath, string relativePath, string newName) =>
        Operation(projectPath, $"rename folder {relativePath} to \"{newName}\"",
            $"Renamed folder {relativePath} to \"{newName}\"", () => inner.RenameFolder(projectPath, relativePath, newName));

    public OperationResult Move(string projectPath, string relativePath, string targetFolderRelativePath) =>
        Operation(projectPath, $"move {relativePath} to {Place(targetFolderRelativePath)}",
            $"Moved {relativePath} to {Place(targetFolderRelativePath)}", () => inner.Move(projectPath, relativePath, targetFolderRelativePath));

    public OperationResult RenameFile(string projectPath, string relativePath, string newName) =>
        Operation(projectPath, $"rename file {relativePath} to \"{newName}\"",
            $"Renamed file {relativePath} to \"{newName}\"", () => inner.RenameFile(projectPath, relativePath, newName));

    public DeletePreview PreviewDelete(string projectPath, string relativePath) =>
        Guard(projectPath, $"look at {relativePath} before deleting it", () => inner.PreviewDelete(projectPath, relativePath));

    public OperationResult Delete(string projectPath, string relativePath)
    {
        var result = Operation(projectPath, $"delete {relativePath}", $"Deleted {relativePath}", () => inner.Delete(projectPath, relativePath));
        if (result is { Succeeded: true, Reason: { } left })
            log.Warning($"{Tag(projectPath)} {left}");
        return result;
    }

    public IReadOnlyList<ProjectEntry> FindUnregisteredFolders(string projectPath) => inner.FindUnregisteredFolders(projectPath);

    public OperationResult AdoptFolder(string projectPath, string relativePath, string? newFolderName) =>
        Operation(projectPath, $"adopt folder {relativePath}",
            newFolderName is null ? $"Adopted folder {relativePath}" : $"Adopted folder {relativePath} as \"{newFolderName}\"",
            () => inner.AdoptFolder(projectPath, relativePath, newFolderName));

    /// <summary>Runs a call that gives an <see cref="OperationResult"/> and writes down how it went.</summary>
    private OperationResult Operation(string projectPath, string attempt, string done, Func<OperationResult> call)
    {
        var result = Guard(projectPath, attempt, call);
        Report(projectPath, result.Succeeded, attempt, done, result.Reason);
        return result;
    }

    private void Report(string projectPath, bool succeeded, string attempt, string done, string? reason)
    {
        if (succeeded)
            log.Info($"{Tag(projectPath)} {done}");
        else
            log.Warning($"{Tag(projectPath)} Couldn't {attempt}: {reason}");
    }

    /// <summary>Runs the call, and if it throws writes that down before letting it go on.</summary>
    private T Guard<T>(string projectPath, string attempt, Func<T> call)
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            log.Error($"{Tag(projectPath)} Couldn't {attempt}: it threw.", ex);
            throw;
        }
    }

    /// <summary>Every line starts with the project, by its folder name.</summary>
    private static string Tag(string projectPath) => $"[{Path.GetFileName(Path.TrimEndingDirectorySeparator(projectPath))}]";

    /// <summary>A folder of the project in words: its path, or "the project folder" for the top.</summary>
    private static string Place(string relativePath) => string.IsNullOrEmpty(relativePath) ? "the project folder" : relativePath;
}
