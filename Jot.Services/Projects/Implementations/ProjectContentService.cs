using Jot.Services.Notes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualBasic.FileIO;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public class ProjectContentService : IProjectContentService
{
    /// <summary>The extension of a note.</summary>
    public const string NoteExtension = ".md";

    /// <summary>The settings file in each folder inside a project.</summary>
    public const string FolderSettingsFileName = "folder.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Keep & and ' readable in a file people may open, rather than writing &.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly bool _useRecycleBin;

    public ProjectContentService() : this(useRecycleBin: true)
    {
    }

    /// <param name="useRecycleBin">False to delete for good, as the tests do so as not to fill the Recycle Bin.</param>
    public ProjectContentService(bool useRecycleBin) => _useRecycleBin = useRecycleBin;

    public FolderListing List(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var folder))
            return new FolderListing([], "That folder is not part of this project.");

        var isRoot = string.Equals(folder, root, StringComparison.OrdinalIgnoreCase);
        if (!Directory.Exists(folder))
            return new FolderListing([], "This folder no longer exists. Refresh to see what is there now.");

        try
        {
            var entries = new List<ProjectEntry>();
            var starred = ReadStarred(root);
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (IsHidden(item) || IsSettingsFile(item, isRoot))
                    continue;

                var relative = Path.GetRelativePath(root, item.FullName);
                var isStarred = starred.Contains(StarKey(relative));
                entries.Add(item is DirectoryInfo directory
                    ? new ProjectEntry(item.Name, ReadDisplayName(directory), relative, true, item.LastWriteTime, 0, HasVisibleChildren(directory), isStarred)
                    : new ProjectEntry(item.Name, ReadNoteTitle((FileInfo)item), relative, false, item.LastWriteTime, ((FileInfo)item).Length, false, isStarred));
            }

            return new FolderListing(entries
                .OrderByDescending(x => x.IsStarred)
                .ThenByDescending(x => x.IsFolder)
                .ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FolderListing([], $"Jot couldn't read this folder: {ex.Message}");
        }
    }

    public string? Stamp(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var folder))
            return null;

        var isRoot = string.Equals(folder, root, StringComparison.OrdinalIgnoreCase);
        try
        {
            var directory = new DirectoryInfo(folder);
            if (!directory.Exists)
                return null;

            var lines = new List<string>();
            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                if (IsHidden(item) || IsSettingsFile(item, isRoot))
                    continue;

                lines.Add(item switch
                {
                    // A folder is listed by the name in its settings file, with an expander if there is anything in it.
                    DirectoryInfo inner => $"d/{inner.Name}/{HasVisibleChildren(inner)}/{StampOfFile(Path.Combine(inner.FullName, FolderSettingsFileName))}",
                    // A note is listed by its heading, so a change to its text counts.
                    FileInfo note when note.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase) =>
                        $"f/{note.Name}/{note.LastWriteTimeUtc.Ticks}/{note.Length}",
                    _ => $"f/{item.Name}",
                });
            }

            lines.Sort(StringComparer.Ordinal);

            // The stars are in the project's settings file.
            lines.Add(StampOfFile(Path.Combine(root, ProjectService.SettingsFileName)));
            return string.Join('\n', lines);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>When a file was last written and how big it is, or empty when there isn't one.</summary>
    private static string StampOfFile(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? $"{file.LastWriteTimeUtc.Ticks}/{file.Length}" : string.Empty;
    }

    public OperationResult CreateFolder(string projectPath, string parentRelativePath, string displayName)
    {
        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        displayName = (displayName ?? string.Empty).Trim();
        if (displayName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var folderName = ProjectNaming.Normalize(displayName);
        if (ProjectNaming.GetFolderProblem(folderName) is { } problem)
            return OperationResult.Refused(problem);

        var path = Path.Combine(parent, folderName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{folderName}\" here.");

        var created = false;
        try
        {
            Directory.CreateDirectory(path);
            created = true;
            File.WriteAllText(
                Path.Combine(path, FolderSettingsFileName),
                JsonSerializer.Serialize(new FolderSettings { Name = displayName }, JsonOptions));
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Don't leave a folder with no settings file behind.
            if (created)
                TryRemoveFolder(path);

            return OperationResult.Refused($"Jot couldn't create the folder: {ex.Message}");
        }
    }

    /// <summary>The largest file that is shown. Bigger ones are refused rather than slowing the screen down.</summary>
    public const int MaxViewableBytes = 512 * 1024;

    public FileContent ReadFile(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileContent(null, "That file is not part of this project.");

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileContent(null, "This file no longer exists. Refresh to see what is there now.");

            if (file.Length > MaxViewableBytes)
                return new FileContent(null, $"This file is too large to show ({file.Length / 1024:N0} KB). Jot shows files up to {MaxViewableBytes / 1024} KB.");

            var bytes = File.ReadAllBytes(path);

            // A zero byte almost never occurs in text, and does in images, archives and documents.
            if (Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8192)) >= 0)
                return new FileContent(null, "This file isn't text, so Jot can't show it.");

            using var stream = new MemoryStream(bytes);
            using var reader = new StreamReader(stream);   // honours a byte-order mark, otherwise UTF-8
            return new FileContent(reader.ReadToEnd(), null, file.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileContent(null, $"Jot couldn't read this file: {ex.Message}");
        }
    }

    /// <summary>The largest picture or PDF that is shown or copied.</summary>
    public const long MaxMediaBytes = 50 * 1024 * 1024;

    public FileBytes ReadBytes(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileBytes(null, "That file is not part of this project.");

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileBytes(null, "This file no longer exists. Refresh to see what is there now.");

            if (file.Length > MaxMediaBytes)
                return new FileBytes(null, $"This file is too large to show ({file.Length / 1024 / 1024:N0} MB). Jot shows pictures and PDFs up to {MaxMediaBytes / 1024 / 1024} MB.");

            // Share with writers: Excel keeps a workbook open while it is being edited, and a plain read would be refused.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return new FileBytes(memory.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileBytes(null, $"Jot couldn't read this file: {ex.Message}");
        }
    }

    public FileCopyResult CopyOut(string projectPath, string relativePath, string destinationFolder)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileCopyResult(false, "That file is not part of this project.");

        if (string.IsNullOrWhiteSpace(destinationFolder))
            return new FileCopyResult(false, "There is no folder to copy it to.");

        return CopyWithoutReplacing(path, destinationFolder, makeFolder: true);
    }

    /// <summary>The kinds of file that can be added to a project from outside: notes, pictures and PDFs.</summary>
    public static bool IsImportable(string fileName) =>
        !fileName.StartsWith('.') && FileKinds.Of(fileName) != FileKind.Text;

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
            return new FileCopyResult(false, $"\"{name}\" can't be added: Jot takes notes (.md), PDFs, Excel workbooks (.xlsx), web pages (.html) and PNG or JPG pictures.");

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
    private static FileCopyResult CopyWithoutReplacing(string sourcePath, string destinationFolder, bool makeFolder)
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
                var target = Path.Combine(destinationFolder, attempt == 0 ? name + extension : $"{name} ({attempt}){extension}");
                if (File.Exists(target) || Directory.Exists(target))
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

    public FileSaveResult WriteFile(string projectPath, string relativePath, string text, DateTime? expectedLastWriteUtc)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileSaveResult(false, "That file is not part of this project.");

        text ??= string.Empty;
        var temp = path + ".jot-tmp";
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileSaveResult(false, "This file no longer exists, so it can't be saved. Refresh to see what is there now.");

            if (file.IsReadOnly)
                return new FileSaveResult(false, "This file is read-only, so Jot can't save changes to it.");

            if (expectedLastWriteUtc is { } expected && file.LastWriteTimeUtc != expected)
                return new FileSaveResult(false, "This file was changed outside Jot after you opened it.", Conflict: true);

            // Keep the file the way it was: its line endings (a new file takes the system's) and whether it has a BOM.
            var existing = File.ReadAllBytes(path);
            var hasBom = existing.Length >= 3 && existing[0] == 0xEF && existing[1] == 0xBB && existing[2] == 0xBF;
            var head = Encoding.UTF8.GetString(existing, 0, Math.Min(existing.Length, 65536));
            var newline = head.Contains("\r\n") ? "\r\n" : head.Contains('\n') ? "\n" : Environment.NewLine;

            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (newline != "\n")
                normalized = normalized.Replace("\n", newline);

            var bytes = new UTF8Encoding(hasBom).GetPreamble().Concat(Encoding.UTF8.GetBytes(normalized)).ToArray();
            if (bytes.Length > MaxViewableBytes)
                return new FileSaveResult(false, $"This is too long to save: Jot works with files up to {MaxViewableBytes / 1024} KB.");

            File.WriteAllBytes(temp, bytes);
            Replace(temp, path);
            return new FileSaveResult(true, null, false, new FileInfo(path).LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return new FileSaveResult(false, $"Jot couldn't save this file: {ex.Message}");
        }
    }

    /// <summary>
    /// Puts <paramref name="temp"/> in the place of <paramref name="path"/>. Windows refuses while the old file is open,
    /// as it is for a moment when the list reads a note's title or another program looks at it, so it is tried again.
    /// </summary>
    private static void Replace(string temp, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(20);
            }
        }
    }

    /// <summary>
    /// What a note's picture folder is named after the note: "plan.md" keeps its pictures in "plan.assets". Such folders
    /// are the note's own, so they are left out of listings and of the review of folders made outside Jot.
    /// </summary>
    public const string AssetsFolderSuffix = ".assets";

    private const int MaxImageBytes = 20 * 1024 * 1024;

    public ImageSaveResult SaveImage(string projectPath, string documentRelativePath, byte[] picture, string? name = null)
    {
        if (!TryResolve(projectPath, documentRelativePath, out var root, out var documentPath) || string.Equals(documentPath, root, StringComparison.OrdinalIgnoreCase))
            return new ImageSaveResult(false, "That note is not part of this project.");

        if (picture is null || NoteInserts.PictureExtension(picture) is not { } extension)
            return new ImageSaveResult(false, "That isn't a picture Jot can save. It takes PNG, JPG, GIF, WebP and BMP.");

        if (picture.Length > MaxImageBytes)
            return new ImageSaveResult(false, $"That picture is too large to save ({picture.Length / 1024 / 1024:N0} MB). Jot saves pictures up to {MaxImageBytes / 1024 / 1024} MB.");

        try
        {
            var folder = Path.GetDirectoryName(documentPath);
            if (folder is null || !Directory.Exists(folder))
                return new ImageSaveResult(false, "The note's folder no longer exists. Refresh and try again.");

            var assetsName = Path.GetFileNameWithoutExtension(documentPath) + AssetsFolderSuffix;
            var assets = Path.Combine(folder, assetsName);
            if (File.Exists(assets))
                return new ImageSaveResult(false, $"There is a file named \"{assetsName}\" where the pictures should go.");

            // A link to somewhere else is not written through, as everywhere else in a project.
            if (Directory.Exists(assets) && new DirectoryInfo(assets).Attributes.HasFlag(FileAttributes.ReparsePoint))
                return new ImageSaveResult(false, $"The \"{assetsName}\" folder is a link to somewhere else, so Jot won't save into it.");

            Directory.CreateDirectory(assets);

            // CreateNew, so two pastes in the same second can't overwrite each other.
            var stem = PictureStem(name) ?? $"image-{DateTime.Now:yyyyMMdd-HHmmss}";
            for (var attempt = 1; attempt <= 100; attempt++)
            {
                var file = attempt == 1 ? stem + extension : $"{stem}-{attempt}{extension}";

                // A name a picture in the trash had isn't used again: text that comes back would show the wrong picture.
                if (File.Exists(Path.Combine(root, PictureCleanup.TrashFolderName, Path.GetRelativePath(root, assets), file)))
                    continue;

                try
                {
                    using var stream = new FileStream(Path.Combine(assets, file), FileMode.CreateNew, FileAccess.Write);
                    stream.Write(picture);
                    return new ImageSaveResult(true, null, $"{Uri.EscapeDataString(assetsName)}/{Uri.EscapeDataString(file)}");
                }
                catch (IOException) when (File.Exists(Path.Combine(assets, file)))
                {
                    // Taken: try the next name.
                }
            }

            return new ImageSaveResult(false, "Jot couldn't find a free name for the picture.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ImageSaveResult(false, $"Jot couldn't save the picture: {ex.Message}");
        }
    }

    /// <summary>The name to save a picture under, from the name of the file it came from: letters, digits, "-" and "_" only. Null when that leaves nothing.</summary>
    private static string? PictureStem(string? name)
    {
        var stem = new string((Path.GetFileNameWithoutExtension(name) ?? string.Empty).Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '-').ToArray());
        stem = string.Join('-', stem.Split('-', StringSplitOptions.RemoveEmptyEntries));
        if (stem.Length > 60)
            stem = stem[..60].TrimEnd('-');

        // "image-" keeps clear of the names Windows reserves for devices, such as "con" and "nul".
        return stem.Length == 0 ? null : stem.Length <= 4 ? "image-" + stem : stem;
    }

    public OperationResult CreateNote(string projectPath, string parentRelativePath, string title)
    {
        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        // "Plan.md" means the note called "Plan", not a note whose file would be "planmd.md".
        title = (title ?? string.Empty).Trim();
        if (title.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase))
            title = title[..^NoteExtension.Length].TrimEnd();

        if (title.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the title to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var baseName = ProjectNaming.Normalize(title);
        if (ProjectNaming.GetProblem(baseName) is { } problem)
            return OperationResult.Refused(problem);

        var fileName = baseName + NoteExtension;
        var path = Path.Combine(parent, fileName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");

        try
        {
            // CreateNew fails rather than replacing a file that appeared since the check above.
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream);
            writer.Write($"# {title}{Environment.NewLine}{Environment.NewLine}");
            return OperationResult.Success();
        }
        catch (IOException) when (File.Exists(path))
        {
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't create the note: {ex.Message}");
        }
    }

    public OperationResult CreateFile(string projectPath, string parentRelativePath, string title, string extension, byte[] content)
    {
        if (!Plugins.Implementations.FileTypeCheck.IsUsableExtension(extension))
            return OperationResult.Refused($"\"{extension}\" can't be used as a file's ending.");

        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        // "Budget.xlsx" means the file called "Budget", not one whose name would be "budgetxlsx.xlsx".
        title = (title ?? string.Empty).Trim();
        if (title.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            title = title[..^extension.Length].TrimEnd();

        if (title.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var baseName = ProjectNaming.Normalize(title);
        if (ProjectNaming.GetProblem(baseName) is { } problem)
            return OperationResult.Refused(problem);

        var fileName = baseName + extension.ToLowerInvariant();
        var path = Path.Combine(parent, fileName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");

        // Written beside the file and moved, so a failure part-way never leaves a damaged file under the real name.
        var temp = Path.Combine(parent, "." + fileName + ".jot-tmp");
        try
        {
            File.WriteAllBytes(temp, content ?? []);
            File.Move(temp, path);
            return OperationResult.Success();
        }
        catch (IOException) when (File.Exists(path))
        {
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't create the file: {ex.Message}");
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public OperationResult RenameNote(string projectPath, string relativePath, string newTitle)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path)
            || string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
            || !path.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That is not a note of this project.");

        newTitle = (newTitle ?? string.Empty).Trim();
        if (newTitle.Length == 0)
            return OperationResult.Refused("Give the note a title.");

        if (newTitle.Contains('\n') || newTitle.Contains('\r'))
            return OperationResult.Refused("A title is one line.");

        if (newTitle.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the title to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        if (!File.Exists(path))
            return OperationResult.Refused("This note no longer exists. Refresh to see what is there now.");

        var oldTitle = ReadNoteHeading(new FileInfo(path));
        var read = ReadFile(projectPath, relativePath);
        if (read.Text is null)
            return OperationResult.Refused(read.Error ?? "Jot couldn't read this note.");

        var written = WriteFile(projectPath, relativePath, NoteTitles.WithTitle(read.Text, newTitle), read.LastWriteUtc);
        if (!written.Succeeded)
            return OperationResult.Refused(written.Reason ?? "Jot couldn't rename the note.");

        // A note with no heading was shown by its file name, which still works as a link, so only a heading's title is followed.
        if (oldTitle is null || oldTitle.Equals(newTitle, StringComparison.CurrentCultureIgnoreCase))
            return OperationResult.Success();

        return UpdateLinks(projectPath, root, path, oldTitle, newTitle);
    }

    /// <summary>Points links to a renamed note at its new title, in every note of the project, and says what was done.</summary>
    private OperationResult UpdateLinks(string projectPath, string root, string renamed, string oldTitle, string newTitle)
    {
        var notes = new List<string>();
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            notes.AddRange(Directory.EnumerateFiles(root, "*" + NoteExtension, options)
                .Where(x => !Path.GetRelativePath(root, x).Split(Path.DirectorySeparatorChar).Any(s => s.StartsWith('.'))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Success();
        }

        // Another note with the old title means a link to it could have meant either: leave them for the user.
        if (notes.Any(x => !string.Equals(x, renamed, StringComparison.OrdinalIgnoreCase)
                           && ReadNoteTitle(new FileInfo(x)).Equals(oldTitle, StringComparison.CurrentCultureIgnoreCase)))
            return OperationResult.Success($"Another note is also called \"{oldTitle}\", so links to that title were left as they are.");

        var updated = 0;
        var failed = 0;
        foreach (var note in notes)
        {
            var relative = Path.GetRelativePath(root, note);
            var text = ReadFile(projectPath, relative);
            if (text.Text is null || !text.Text.Contains("[[", StringComparison.Ordinal))
                continue;

            var changed = NoteTitles.RenameLinks(text.Text.Replace("\r\n", "\n"), oldTitle, newTitle, out var count);
            if (count == 0)
                continue;

            if (WriteFile(projectPath, relative, changed, text.LastWriteUtc).Succeeded)
            {
                // A note linking to itself is changed too, but it is the one being renamed, so it isn't "another note".
                if (!string.Equals(note, renamed, StringComparison.OrdinalIgnoreCase))
                    updated++;
            }
            else
                failed++;
        }

        var said = updated switch { 0 => null, 1 => "Updated the links in 1 other note.", _ => $"Updated the links in {updated} notes." };
        if (failed > 0)
            said = (said is null ? string.Empty : said + " ") + $"Jot couldn't update links in {failed} note{(failed == 1 ? "" : "s")}.";

        return OperationResult.Success(said);
    }

    #region Stars

    /// <summary>The key in the project's settings file that holds the paths of the starred files and folders.</summary>
    private const string StarredKey = "Starred";

    /// <summary>How a path is written in the settings file: forward slashes, so the file reads the same wherever it goes.</summary>
    private static string StarKey(string relativePath) => relativePath.Replace('\\', '/');

    /// <summary>The paths of the starred files and folders (as <see cref="StarKey"/> writes them). Empty when there are none or the settings can't be read.</summary>
    private static HashSet<string> ReadStarred(string root)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = Path.Combine(root, ProjectService.SettingsFileName);
            if (File.Exists(path) && JsonNode.Parse(ReadShared(path)) is JsonObject settings && settings[StarredKey] is JsonArray list)
            {
                foreach (var item in list)
                {
                    if (item is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text))
                        set.Add(StarKey(text));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Stars are a convenience: if they can't be read, nothing is starred.
        }

        return set;
    }

    /// <summary>
    /// Changes the starred paths, leaving everything else in the settings file as it is. The file is written beside itself
    /// and swapped in, so a failure part-way never leaves it damaged.
    /// </summary>
    /// <param name="change">Receives the starred paths and changes them; returns whether anything changed.</param>
    private static OperationResult ChangeStarred(string root, Func<HashSet<string>, bool> change)
    {
        var path = Path.Combine(root, ProjectService.SettingsFileName);
        var temp = path + ".jot-tmp";
        try
        {
            var settings = new JsonObject();
            if (File.Exists(path))
            {
                try
                {
                    settings = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                        ?? throw new JsonException("The settings file isn't a JSON object.");
                }
                catch (JsonException)
                {
                    return OperationResult.Refused("The project's settings file can't be read, so Jot hasn't changed it.");
                }
            }

            var starred = ReadStarred(root);
            if (!change(starred))
                return OperationResult.Success();

            var list = new JsonArray();
            foreach (var item in starred.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                list.Add(item);

            if (list.Count == 0)
                settings.Remove(StarredKey);
            else
                settings[StarredKey] = list;

            File.WriteAllText(temp, settings.ToJsonString(JsonOptions));
            Replace(temp, path);
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't save the star: {ex.Message}");
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public OperationResult SetStarred(string projectPath, string relativePath, bool starred)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var item)
            || string.Equals(item, root, StringComparison.OrdinalIgnoreCase)
            || !(File.Exists(item) || Directory.Exists(item)))
            return OperationResult.Refused("That is no longer there. Refresh and try again.");

        var key = StarKey(Path.GetRelativePath(root, item));
        return ChangeStarred(root, set => starred ? set.Add(key) : set.Remove(key));
    }

    /// <summary>Drops the stars of what has been deleted: its own, and for a folder those of what was in it.</summary>
    private static void ForgetStars(string root, string relative)
    {
        var key = StarKey(relative);
        ChangeStarred(root, set => set.RemoveWhere(x =>
            (x.Equals(key, StringComparison.OrdinalIgnoreCase) || x.StartsWith(key + "/", StringComparison.OrdinalIgnoreCase))
            && !File.Exists(Path.Combine(root, x)) && !Directory.Exists(Path.Combine(root, x))) > 0);
    }

    /// <summary>Moves the stars of what was moved with it: its own, and for a folder those of everything inside.</summary>
    private static void MoveStars(string root, string oldRelative, string newRelative)
    {
        var from = StarKey(oldRelative);
        var to = StarKey(newRelative);
        ChangeStarred(root, set =>
        {
            var moved = set.Where(x => x.Equals(from, StringComparison.OrdinalIgnoreCase)
                                       || x.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var old in moved)
            {
                set.Remove(old);
                set.Add(to + old[from.Length..]);
            }

            return moved.Count > 0;
        });
    }

    #endregion

    public OperationResult RenameFolder(string projectPath, string relativePath, string newName)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That folder is not part of this project.");

        var folder = new DirectoryInfo(path);
        if (!folder.Exists)
            return OperationResult.Refused("That folder no longer exists. Refresh and try again.");

        if (IsLinkElsewhere(folder))
            return OperationResult.Refused($"\"{folder.Name}\" is a link to somewhere else, so it can't be renamed.");

        newName = (newName ?? string.Empty).Trim();
        if (newName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var folderName = ProjectNaming.Normalize(newName);
        if (ProjectNaming.GetFolderProblem(folderName) is { } problem)
            return OperationResult.Refused(problem);

        // The path as it is on disk, whatever case it was asked for in.
        var parent = folder.Parent!;
        var current = parent.EnumerateDirectories().FirstOrDefault(x => x.Name.Equals(folder.Name, StringComparison.OrdinalIgnoreCase))?.Name ?? folder.Name;
        var from = Path.Combine(parent.FullName, current);
        var to = Path.Combine(parent.FullName, folderName);
        var moves = !string.Equals(current, folderName, StringComparison.Ordinal);
        if (!string.Equals(current, folderName, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(to) || File.Exists(to)))
            return OperationResult.Refused($"There is already something named \"{folderName}\" here.");

        var moved = false;
        try
        {
            // Read before anything moves: a settings file that can't be read is not written over.
            var settingsPath = Path.Combine(from, FolderSettingsFileName);
            var settings = new JsonObject();
            if (File.Exists(settingsPath))
            {
                try
                {
                    settings = JsonNode.Parse(ReadShared(settingsPath)) as JsonObject
                        ?? throw new JsonException("The settings file isn't a JSON object.");
                }
                catch (JsonException)
                {
                    return OperationResult.Refused("The folder's settings file can't be read, so Jot hasn't renamed the folder.");
                }
            }

            if (moves)
            {
                var renamed = FolderRename.Move(from, to, "this folder");
                if (!renamed.Succeeded)
                    return renamed;

                moved = true;
            }

            // What was typed is the folder's title, whatever its name on disk had to become.
            settings[nameof(FolderSettings.Name)] = newName;
            settingsPath = Path.Combine(to, FolderSettingsFileName);
            var temp = settingsPath + ".jot-tmp";
            try
            {
                File.WriteAllText(temp, settings.ToJsonString(JsonOptions));
                Replace(temp, settingsPath);
            }
            finally
            {
                TryDelete(temp);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // All or nothing: a folder with its old title under a new name would be neither.
            if (moved)
            {
                try
                {
                    FolderRename.Move(to, from, "this folder");
                }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                {
                    MoveStars(root, Path.GetRelativePath(root, from), Path.GetRelativePath(root, to));
                    return OperationResult.Success($"The folder is now \"{folderName}\", but Jot couldn't save its title: {ex.Message}");
                }
            }

            return OperationResult.Refused(IsInUse(ex, isFolder: true)
                ? $"Jot couldn't rename \"{current}\": something in it is open in another program. Close it there and try again."
                : $"Jot couldn't rename \"{current}\": {ex.Message}");
        }

        // Stars are kept by path, so those of the folder and of everything in it are moved to the new one.
        if (moves)
            MoveStars(root, Path.GetRelativePath(root, from), Path.GetRelativePath(root, to));

        return OperationResult.Success();
    }

    public OperationResult Move(string projectPath, string relativePath, string targetFolderRelativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var source)
            || string.Equals(source, root, StringComparison.OrdinalIgnoreCase)
            || !TryResolve(projectPath, targetFolderRelativePath, out _, out var targetFolder))
            return OperationResult.Refused("That is not part of this project.");

        var isFolder = Directory.Exists(source);
        if (!isFolder && !File.Exists(source))
            return OperationResult.Refused("That no longer exists. Refresh and try again.");

        if (!Directory.Exists(targetFolder))
            return OperationResult.Refused("The folder you are moving it to no longer exists. Refresh and try again.");

        FileSystemInfo item = isFolder ? new DirectoryInfo(source) : new FileInfo(source);
        var currentFolder = Path.GetDirectoryName(source)!;
        if (IsLink(item) || IsSettingsFile(item, string.Equals(currentFolder, root, StringComparison.OrdinalIgnoreCase)))
            return OperationResult.Refused($"\"{item.Name}\" can't be moved.");

        if (string.Equals(currentFolder, targetFolder, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Success();

        if (isFolder && (string.Equals(targetFolder, source, StringComparison.OrdinalIgnoreCase)
                         || targetFolder.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            return OperationResult.Refused("A folder can't be moved into itself.");

        var destination = Path.Combine(targetFolder, item.Name);
        if (Directory.Exists(destination) || File.Exists(destination))
            return OperationResult.Refused($"There is already something named \"{item.Name}\" in that folder.");

        // A note's pictures go with it, or its links would lead nowhere.
        string? assetsFrom = null, assetsTo = null;
        if (!isFolder && item.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
        {
            var assetsName = Path.GetFileNameWithoutExtension(item.Name) + AssetsFolderSuffix;
            var from = Path.Combine(currentFolder, assetsName);
            if (Directory.Exists(from))
            {
                var to = Path.Combine(targetFolder, assetsName);
                if (Directory.Exists(to) || File.Exists(to))
                    return OperationResult.Refused($"There is already something named \"{assetsName}\" in that folder, where this note's pictures would go.");

                assetsFrom = from;
                assetsTo = to;
            }
        }

        try
        {
            if (isFolder)
                Directory.Move(source, destination);
            else
                File.Move(source, destination);

            if (assetsFrom is not null && assetsTo is not null)
            {
                try
                {
                    Directory.Move(assetsFrom, assetsTo);
                }
                catch
                {
                    // Put the note back, so it and its pictures stay together.
                    File.Move(destination, source);
                    throw;
                }
            }

            // A star goes with what was starred. If it can't be moved the move still stands, and the star is lost, which is harmless.
            MoveStars(root, Path.GetRelativePath(root, source), Path.GetRelativePath(root, destination));
            return OperationResult.Success();
        }
        catch (Exception ex) when (IsInUse(ex, isFolder))
        {
            return OperationResult.Refused(isFolder
                ? $"Jot couldn't move \"{item.Name}\": something in it is open in another program. Close it there and try again."
                : $"\"{item.Name}\" is open in another program, so it can't be moved. Close it there and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't move \"{item.Name}\": {ex.Message}");
        }
    }

    /// <summary>
    /// True when a file couldn't be moved because a program has it open: Windows reports a sharing or lock violation. For a
    /// folder, a file open inside it shows up as access being denied.
    /// </summary>
    private static bool IsInUse(Exception ex, bool isFolder)
    {
        const int accessDenied = 5, sharingViolation = 32, lockViolation = 33;
        var code = ex.HResult & 0xFFFF;
        return ex is IOException && (code is sharingViolation or lockViolation || (isFolder && code == accessDenied))
               || ex is UnauthorizedAccessException && isFolder;
    }

    #region Deleting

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

    #endregion

    public IReadOnlyList<ProjectEntry> FindUnregisteredFolders(string projectPath)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));
        var found = new List<ProjectEntry>();

        try
        {
            if (Directory.Exists(root))
                Collect(new DirectoryInfo(root), root, found);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Return what was found before the trouble.
        }

        return found;
    }

    private static void Collect(DirectoryInfo folder, string root, List<ProjectEntry> found)
    {
        IEnumerable<DirectoryInfo> subfolders;
        try
        {
            subfolders = folder.EnumerateDirectories().Where(x => !IsHidden(x) && !IsLink(x)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var subfolder in subfolders)
        {
            if (!File.Exists(Path.Combine(subfolder.FullName, FolderSettingsFileName)))
                found.Add(new ProjectEntry(subfolder.Name, subfolder.Name, Path.GetRelativePath(root, subfolder.FullName), true, subfolder.LastWriteTime, 0, false));

            Collect(subfolder, root, found);
        }
    }

    public OperationResult AdoptFolder(string projectPath, string relativePath, string? newFolderName)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(path))
            return OperationResult.Refused("That folder no longer exists. Refresh and try again.");

        var originalName = Path.GetFileName(path);

        try
        {
            if (File.Exists(Path.Combine(path, FolderSettingsFileName)))
                return OperationResult.Success();

            if (newFolderName is not null && !string.Equals(newFolderName, originalName, StringComparison.Ordinal))
            {
                var normalized = ProjectNaming.Normalize(newFolderName);
                if (ProjectNaming.GetFolderProblem(normalized) is { } problem)
                    return OperationResult.Refused(problem);

                var target = Path.Combine(Path.GetDirectoryName(path)!, normalized);
                var renamed = FolderRename.Move(path, target, "this folder");
                if (!renamed.Succeeded)
                    return renamed;

                // A folder can be starred before it is renamed, and so can what is in it.
                MoveStars(root, Path.GetRelativePath(root, path), Path.GetRelativePath(root, target));
                path = target;
            }

            // The name the folder had when it was found is its display name, however it is renamed.
            File.WriteAllText(
                Path.Combine(path, FolderSettingsFileName),
                JsonSerializer.Serialize(new FolderSettings { Name = originalName }, JsonOptions));
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't update \"{originalName}\": {ex.Message}");
        }
    }

    /// <summary>A junction or symbolic link. Jot doesn't look inside or write to these, since they lead somewhere else.</summary>
    private static bool IsLink(FileSystemInfo item) => item.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Resolves a project-relative folder to a full path, refusing anything that ends up outside the project.</summary>
    private static bool TryResolve(string projectPath, string? relativePath, out string root, out string folder)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, relativePath ?? string.Empty)));

        return string.Equals(folder, root, StringComparison.OrdinalIgnoreCase)
            || folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHidden(FileSystemInfo item) =>
        item.Name.StartsWith('.') || item.Name.EndsWith(".jot-tmp", StringComparison.OrdinalIgnoreCase) || item.Attributes.HasFlag(FileAttributes.Hidden) || item.Attributes.HasFlag(FileAttributes.System)
        || (item is DirectoryInfo && (item.Name.EndsWith(AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase)
            // Where plugins are kept: machinery, not notes.
            || Plugins.PluginFolders.IsPluginsFolder(item.Name)));

    /// <summary>Jot's own files: project.json at the root of the project, and folder.json in each folder.</summary>
    private static bool IsSettingsFile(FileSystemInfo item, bool isRoot) =>
        item is FileInfo
        && (item.Name.Equals(FolderSettingsFileName, StringComparison.OrdinalIgnoreCase)
            || (isRoot && item.Name.Equals(ProjectService.SettingsFileName, StringComparison.OrdinalIgnoreCase)));

    private static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static string ReadShared(string path)
    {
        using var reader = new StreamReader(OpenShared(path));
        return reader.ReadToEnd();
    }

    /// <summary>The name from the folder's settings file, or the folder's own name when it has none or it can't be read.</summary>
    private static string ReadDisplayName(DirectoryInfo directory)
    {
        try
        {
            var settingsPath = Path.Combine(directory.FullName, FolderSettingsFileName);
            if (File.Exists(settingsPath)
                && JsonSerializer.Deserialize<FolderSettings>(ReadShared(settingsPath)) is { } read
                && !string.IsNullOrWhiteSpace(read.Name))
                return read.Name;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // An unreadable settings file just means the folder's own name is shown.
        }

        return directory.Name;
    }

    /// <summary>
    /// What a file is listed as: a note by its heading, or else by its file name without the <c>.md</c>; any other file by
    /// its file name.
    /// </summary>
    private static string ReadNoteTitle(FileInfo file)
    {
        if (!file.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
            return file.Name;

        return ReadNoteHeading(file) ?? Path.GetFileNameWithoutExtension(file.Name);
    }

    /// <summary>The text of a note's first line when that is a level-one heading (<c>#</c>), or null when it isn't or the note can't be read.</summary>
    private static string? ReadNoteHeading(FileInfo file)
    {
        try
        {
            using var reader = new StreamReader(OpenShared(file.FullName));

            // Skip blank lines at the top, but don't read further than the start of the file.
            for (var i = 0; i < 5; i++)
            {
                var line = reader.ReadLine();
                if (line is null)
                    break;

                line = line.Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith("# ", StringComparison.Ordinal) && line[2..].Trim() is { Length: > 0 } title)
                    return title;

                break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable note is shown by its file name.
        }

        return null;
    }

    /// <summary>Whether the folder holds anything a listing would show, so a tree knows to offer an expander.</summary>
    private static bool HasVisibleChildren(DirectoryInfo directory)
    {
        try
        {
            return directory.EnumerateFileSystemInfos().Any(x => !IsHidden(x) && !IsSettingsFile(x, isRoot: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryRemoveFolder(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done.
        }
    }
}
