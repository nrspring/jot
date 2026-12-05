using System.Text.Json;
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
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (IsHidden(item) || IsSettingsFile(item, isRoot))
                    continue;

                var relative = Path.GetRelativePath(root, item.FullName);
                entries.Add(item is DirectoryInfo directory
                    ? new ProjectEntry(item.Name, ReadDisplayName(directory), relative, true, item.LastWriteTime, 0, HasVisibleChildren(directory))
                    : new ProjectEntry(item.Name, ReadNoteTitle((FileInfo)item), relative, false, item.LastWriteTime, ((FileInfo)item).Length, false));
            }

            return new FolderListing(entries
                .OrderByDescending(x => x.IsFolder)
                .ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FolderListing([], $"Jot couldn't read this folder: {ex.Message}");
        }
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
        if (ProjectNaming.GetProblem(folderName) is { } problem)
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
            return new FileContent(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileContent(null, $"Jot couldn't read this file: {ex.Message}");
        }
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
                if (ProjectNaming.GetProblem(normalized) is { } problem)
                    return OperationResult.Refused(problem);

                var target = Path.Combine(Path.GetDirectoryName(path)!, normalized);
                var renamed = FolderRename.Move(path, target, "this folder");
                if (!renamed.Succeeded)
                    return renamed;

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
        item.Name.StartsWith('.') || item.Attributes.HasFlag(FileAttributes.Hidden) || item.Attributes.HasFlag(FileAttributes.System);

    /// <summary>Jot's own files: project.json at the root of the project, and folder.json in each folder.</summary>
    private static bool IsSettingsFile(FileSystemInfo item, bool isRoot) =>
        item is FileInfo
        && (item.Name.Equals(FolderSettingsFileName, StringComparison.OrdinalIgnoreCase)
            || (isRoot && item.Name.Equals(ProjectService.SettingsFileName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The name from the folder's settings file, or the folder's own name when it has none or it can't be read.</summary>
    private static string ReadDisplayName(DirectoryInfo directory)
    {
        try
        {
            var settingsPath = Path.Combine(directory.FullName, FolderSettingsFileName);
            if (File.Exists(settingsPath)
                && JsonSerializer.Deserialize<FolderSettings>(File.ReadAllText(settingsPath)) is { } read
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
    /// A note's title: the text of its first line when that is a level-one heading (<c>#</c>). Anything else, or a file
    /// that isn't a note or can't be read, is shown by its file name.
    /// </summary>
    private static string ReadNoteTitle(FileInfo file)
    {
        if (!file.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
            return file.Name;

        try
        {
            using var reader = new StreamReader(file.FullName);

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

        return file.Name;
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
