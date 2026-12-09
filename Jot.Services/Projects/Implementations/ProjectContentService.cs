using System.Text.Json;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService : IProjectContentService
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

                entries.Add(EntryOf(item, root, starred));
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

    /// <summary>How a file or folder is listed: its title, whether it is starred, and so on.</summary>
    private static ProjectEntry EntryOf(FileSystemInfo item, string root, HashSet<string> starred)
    {
        var relative = Path.GetRelativePath(root, item.FullName);
        var isStarred = starred.Contains(StarKey(relative));
        return item is DirectoryInfo directory
            ? new ProjectEntry(item.Name, ReadDisplayName(directory), relative, true, item.LastWriteTime, 0, HasVisibleChildren(directory), isStarred)
            : new ProjectEntry(item.Name, ReadNoteTitle((FileInfo)item), relative, false, item.LastWriteTime, ((FileInfo)item).Length, false, isStarred);
    }

    public ProjectEntry? Describe(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            FileSystemInfo item = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            var isRoot = string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase);
            if (!item.Exists || IsHidden(item) || IsSettingsFile(item, isRoot))
                return null;

            return EntryOf(item, root, ReadStarred(root));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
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

    internal static bool IsHidden(FileSystemInfo item) =>
        item.Name.StartsWith('.') || item.Name.EndsWith(".jot-tmp", StringComparison.OrdinalIgnoreCase) || item.Attributes.HasFlag(FileAttributes.Hidden) || item.Attributes.HasFlag(FileAttributes.System)
        || (item is DirectoryInfo && (item.Name.EndsWith(AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase)
            // Where plugins are kept: machinery, not notes.
            || Plugins.PluginFolders.IsPluginsFolder(item.Name)));

    /// <summary>Jot's own files: project.json at the root of the project, and folder.json in each folder.</summary>
    internal static bool IsSettingsFile(FileSystemInfo item, bool isRoot) =>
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
    internal static string ReadDisplayName(DirectoryInfo directory)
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
    internal static string? ReadNoteHeading(FileInfo file)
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
