using Microsoft.VisualBasic.FileIO;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
    public DeletePreview PreviewDelete(string projectPath, string relativePath)
    {
        if (!TryFindDeletable(projectPath, relativePath, out _, out var item, out var problem))
            return new DeletePreview(problem);

        var files = 0;
        var folders = 0;
        var pictures = 0;
        string? assetsName = null;
        try
        {
            if (item is DirectoryInfo folder)
            {
                CountContents(folder, ref files, ref folders, ref pictures);
            }
            else if (AssetsOf((FileInfo)item) is { } assets && !IsLinkElsewhere(assets))
            {
                assetsName = assets.Name;
                pictures = CountFiles(assets);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DeletePreview($"Jot couldn't look inside \"{item.Name}\": {ex.Message}");
        }

        return new DeletePreview(null, item is DirectoryInfo, files, folders, assetsName, pictures, IsRecycled(item.FullName));
    }

    public OperationResult Delete(string projectPath, string relativePath)
    {
        if (!TryFindDeletable(projectPath, relativePath, out var root, out var item, out var problem))
            return OperationResult.Refused(problem);

        // Looked for before the note goes, while it is still clear whose folder it is.
        var assets = item is FileInfo file ? AssetsOf(file) : null;
        try
        {
            // The note goes first: if it can't, nothing of it is touched.
            if (Remove(item) is { } failure)
                return OperationResult.Refused($"Jot couldn't delete \"{item.Name}\": {failure}");

            if (assets is null)
                return OperationResult.Success();

            if (IsLinkElsewhere(assets))
                return OperationResult.Success($"\"{item.Name}\" was deleted. Its \"{assets.Name}\" folder is a link to somewhere else, so Jot left it alone.");

            return Remove(assets) is { } left
                ? OperationResult.Success($"\"{item.Name}\" was deleted, but its pictures folder \"{assets.Name}\" couldn't be: {left}")
                : OperationResult.Success();
        }
        finally
        {
            // Whatever has gone loses its star, so a new file of the same name doesn't start out with it.
            ForgetStars(root, Path.GetRelativePath(root, item.FullName));
        }
    }

    /// <summary>The file or folder to delete, or why it isn't one that can be.</summary>
    private static bool TryFindDeletable(string projectPath, string relativePath, out string root, out FileSystemInfo item, out string problem)
    {
        item = null!;
        problem = string.Empty;
        if (!TryResolve(projectPath, relativePath, out root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
        {
            problem = "That is not part of this project.";
            return false;
        }

        item = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (!item.Exists)
            problem = "That no longer exists. Refresh to see what is there now.";
        else if (IsLinkElsewhere(item) || IsSettingsFile(item, string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase)))
            problem = $"\"{item.Name}\" can't be deleted.";

        return problem.Length == 0;
    }

    /// <summary>A junction or symbolic link, as opposed to the other things Windows marks as a "reparse point", such as a file OneDrive holds.</summary>
    private static bool IsLinkElsewhere(FileSystemInfo item) => item.LinkTarget is not null;

    /// <summary>A note's pictures folder, if it has one.</summary>
    private static DirectoryInfo? AssetsOf(FileInfo note)
    {
        if (!note.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
            return null;

        var assets = new DirectoryInfo(Path.Combine(note.DirectoryName!, Path.GetFileNameWithoutExtension(note.Name) + AssetsFolderSuffix));
        return assets.Exists ? assets : null;
    }

    /// <summary>Whether deleting this puts it in the Recycle Bin: only Windows has one, and only on this computer's own drives.</summary>
    private bool IsRecycled(string path)
    {
        if (!_useRecycleBin || !OperatingSystem.IsWindows())
            return false;

        try
        {
            return new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Fixed;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;   // A network path has no drive letter to ask about.
        }
    }

    /// <summary>Takes a file or a folder and all that is in it away. Returns why it couldn't, or null when it is gone.</summary>
    private string? Remove(FileSystemInfo item)
    {
        var isFolder = item is DirectoryInfo;
        try
        {
            if (_useRecycleBin && OperatingSystem.IsWindows())
            {
                if (isFolder)
                    FileSystem.DeleteDirectory(item.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
                else
                    FileSystem.DeleteFile(item.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            }
            else if (isFolder)
            {
                Directory.Delete(item.FullName, recursive: true);
            }
            else
            {
                File.Delete(item.FullName);
            }

            return Directory.Exists(item.FullName) || File.Exists(item.FullName) ? "some of it is still there. Another program may have it open." : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OperationCanceledException or System.Security.SecurityException)
        {
            return ex.Message;
        }
    }

    /// <summary>Counts what a folder holds, as the list shows it, with the pictures of its notes counted apart.</summary>
    private static void CountContents(DirectoryInfo folder, ref int files, ref int folders, ref int pictures)
    {
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (item is DirectoryInfo assets && item.Name.EndsWith(AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase))
            {
                if (!IsLinkElsewhere(assets))
                    pictures += CountFiles(assets);
            }
            else if (IsHidden(item) || IsSettingsFile(item, isRoot: false))
            {
                continue;
            }
            else if (item is DirectoryInfo inner)
            {
                folders++;
                if (!IsLinkElsewhere(inner))
                    CountContents(inner, ref files, ref folders, ref pictures);
            }
            else
            {
                files++;
            }
        }
    }

    private static int CountFiles(DirectoryInfo folder) =>
        folder.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }).Count();
}
