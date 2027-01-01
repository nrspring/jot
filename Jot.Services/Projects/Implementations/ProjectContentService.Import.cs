using Jot.Services.Projects.Models;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
    public FileCopyResult CopyIntoNewFolder(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var sourcePath)
            || string.Equals(sourcePath, root, StringComparison.OrdinalIgnoreCase))
            return new FileCopyResult(false, "That file is not part of this project.");

        var source = new FileInfo(sourcePath);
        var parent = source.DirectoryName!;
        var folderName = Path.GetFileNameWithoutExtension(source.Name);
        if (folderName.Length == 0 || folderName.StartsWith('.')
            || folderName.EndsWith(AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase)
            || folderName.EndsWith(".jot-tmp", StringComparison.OrdinalIgnoreCase)
            || Plugins.PluginFolders.IsPluginsFolder(folderName)
            || (OperatingSystem.IsWindows() && (folderName.EndsWith('.') || folderName.EndsWith(' '))))
            return new FileCopyResult(false, $"Jot can't use \"{folderName}\" as a folder name.");

        var destination = Path.Combine(parent, folderName);
        var collision = $"There is already something named \"{folderName}\" here.";
        if (Path.Exists(destination))
            return new FileCopyResult(false, collision);

        string? staging = null;
        try
        {
            if (!source.Exists)
                return new FileCopyResult(false, "This file no longer exists. Refresh to see what is there now.");

            if (IsHidden(source) || IsSettingsFile(source, string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
                || IsLinkElsewhere(source))
                return new FileCopyResult(false, $"\"{source.Name}\" can't be copied into a new folder.");

            var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var folder = source.Directory;
            while (folder is not null && !folder.FullName.Equals(root, comparison))
            {
                if (IsLinkElsewhere(folder))
                    return new FileCopyResult(false, $"\"{folder.Name}\" is a link to somewhere else.");

                folder = folder.Parent;
            }

            if (folder is null)
                return new FileCopyResult(false, "That file is not part of this project.");

            // Only publish the new folder once the file and any pictures have been copied.
            staging = Directory.CreateDirectory(Path.Combine(parent, $".{Guid.NewGuid():N}.jot-tmp")).FullName;
            using (var input = OpenShared(sourcePath))
            using (var output = new FileStream(Path.Combine(staging, source.Name), FileMode.CreateNew, FileAccess.Write))
                input.CopyTo(output);

            if (AssetsOf(source) is { } assets && !IsLinkElsewhere(assets))
            {
                var pictures = Directory.CreateDirectory(Path.Combine(staging, assets.Name));
                CopyFolder(assets, pictures.FullName);
            }

            WriteFolderSettings(staging, folderName);
            Directory.Move(staging, destination);
            staging = null;
            return new FileCopyResult(true, null, Path.Combine(destination, source.Name));
        }
        catch (IOException) when (Path.Exists(destination))
        {
            return new FileCopyResult(false, collision);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new FileCopyResult(false, $"Jot couldn't copy \"{source.Name}\": {ex.Message}");
        }
        finally
        {
            if (staging is not null)
                TryRemoveFolder(staging);
        }
    }

    /// <summary>
    /// What can be added to a project from outside: any file. Jot keeps notes, text files, pictures and PDFs itself, and
    /// plugins show or edit the rest; a file nothing can show is still kept, with an offer to open it in another program.
    /// Hidden files (a name starting with a dot, such as <c>.env</c>) are the exception.
    /// </summary>
    public static bool IsImportable(string fileName) => !fileName.StartsWith('.');

    public FileCopyResult Import(string projectPath, string targetFolderRelativePath, string sourcePath)
    {
        if (!TryResolve(projectPath, targetFolderRelativePath, out _, out var targetFolder))
            return new FileCopyResult(false, "That folder is not part of this project.");

        if (!Directory.Exists(targetFolder))
            return new FileCopyResult(false, "The folder you dropped it on no longer exists. Refresh and try again.");

        var name = Path.GetFileName(sourcePath);
        if (Directory.Exists(sourcePath))
            return new FileCopyResult(false, $"\"{name}\" is a folder. Jot adds files, not folders.");

        if (!File.Exists(sourcePath))
            return new FileCopyResult(false, $"\"{name}\" couldn't be found.");

        if (!IsImportable(name))
            return new FileCopyResult(false, $"\"{name}\" can't be added: its name starts with a dot, which makes it a hidden file.");

        try
        {
            var size = new FileInfo(sourcePath).Length;
            var limit = FileKinds.Of(name) == FileKind.Note ? MaxViewableBytes : MaxMediaBytes;
            if (size > limit)
                return new FileCopyResult(false, $"\"{name}\" is too large to add ({size / 1024 / 1024:N0} MB). The limit for this kind of file is {limit / 1024 / 1024:N0} MB.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileCopyResult(false, $"Jot couldn't read \"{name}\": {ex.Message}");
        }

        // A note's pictures are in the folder beside it, named after it, and its links lead there: bring them along.
        var assetsSource = Path.Combine(Path.GetDirectoryName(sourcePath) ?? string.Empty, Path.GetFileNameWithoutExtension(name) + AssetsFolderSuffix);
        if (FileKinds.Of(name) == FileKind.Note && Directory.Exists(assetsSource) && !IsLink(new DirectoryInfo(assetsSource)))
            return ImportNoteWithPictures(sourcePath, assetsSource, targetFolder);

        return CopyWithoutReplacing(sourcePath, targetFolder, makeFolder: false);
    }

    /// <summary>
    /// Copies a note and its pictures folder. Both keep their names, since the note's links name the folder: if either name
    /// is taken the note isn't added, rather than added with pictures it can't find. A copy that fails part-way is removed.
    /// </summary>
    private static FileCopyResult ImportNoteWithPictures(string notePath, string assetsSource, string targetFolder)
    {
        var name = Path.GetFileName(notePath);
        var noteTarget = Path.Combine(targetFolder, name);
        var assetsTarget = Path.Combine(targetFolder, Path.GetFileName(assetsSource));
        if (File.Exists(noteTarget) || Directory.Exists(noteTarget) || File.Exists(assetsTarget) || Directory.Exists(assetsTarget))
            return new FileCopyResult(false, $"There is already a note named \"{name}\" (or its pictures folder) in that folder. Under another name its pictures wouldn't show, so it wasn't added.");

        var madeNote = false;
        var madeAssets = false;
        try
        {
            using (var source = new FileStream(notePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new FileStream(noteTarget, FileMode.CreateNew, FileAccess.Write))
            {
                madeNote = true;
                source.CopyTo(copy);
            }

            Directory.CreateDirectory(assetsTarget);
            madeAssets = true;
            CopyFolder(new DirectoryInfo(assetsSource), assetsTarget);
            return new FileCopyResult(true, null, noteTarget);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Only what was made here is removed: both names were free before the copy started.
            if (madeNote)
                TryDelete(noteTarget);
            if (madeAssets)
                TryRemoveFolder(assetsTarget);

            return new FileCopyResult(false, $"Jot couldn't add \"{name}\" and its pictures: {ex.Message}");
        }
    }

    /// <summary>Copies a folder's files and subfolders. Links are left out, as everywhere else.</summary>
    private static void CopyFolder(DirectoryInfo source, string destination)
    {
        foreach (var item in source.EnumerateFileSystemInfos())
        {
            if (IsLink(item))
                continue;

            var target = Path.Combine(destination, item.Name);
            if (item is DirectoryInfo folder)
            {
                Directory.CreateDirectory(target);
                CopyFolder(folder, target);
                continue;
            }

            using var input = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            input.CopyTo(output);
        }
    }

    /// <summary>
    /// Copies a file into a folder under its own name, or with a number added ("report (1).pdf") if that name is taken.
    /// Nothing already there is replaced, and a copy that fails part-way is not left behind.
    /// </summary>
    private static FileCopyResult CopyWithoutReplacing(string sourcePath, string destinationFolder, bool makeFolder, string? reservedFolder = null)
    {
        try
        {
            if (!File.Exists(sourcePath))
                return new FileCopyResult(false, "This file no longer exists. Refresh to see what is there now.");

            if (makeFolder)
                Directory.CreateDirectory(destinationFolder);

            var name = Path.GetFileNameWithoutExtension(sourcePath);
            var extension = Path.GetExtension(sourcePath);

            // CreateNew fails rather than replacing a file that appears between the check and the copy, so try the next number.
            for (var attempt = 0; attempt < 1000; attempt++)
            {
                var fileName = attempt == 0 ? name + extension : $"{name} ({attempt}){extension}";
                var target = Path.Combine(destinationFolder, fileName);
                if (File.Exists(target) || Directory.Exists(target) || (reservedFolder is not null && File.Exists(Path.Combine(reservedFolder, fileName))))
                    continue;

                FileStream copy;
                try
                {
                    copy = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                }
                catch (IOException) when (File.Exists(target))
                {
                    continue;   // taken just now by something else
                }

                var finished = false;
                try
                {
                    using (copy)
                    using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        source.CopyTo(copy);

                    finished = true;
                    return new FileCopyResult(true, null, target);
                }
                finally
                {
                    // Don't leave half a file behind. This one is ours: it was made just above.
                    if (!finished)
                        TryDelete(target);
                }
            }

            return new FileCopyResult(false, "There are too many copies of this file in that folder already.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new FileCopyResult(false, $"Jot couldn't copy the file: {ex.Message}");
        }
    }
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left as it is.
        }
    }
}
