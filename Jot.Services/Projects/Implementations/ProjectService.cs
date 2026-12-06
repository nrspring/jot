using System.Text.Json;
using System.Text.Json.Nodes;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public class ProjectService(ISettingsService settings) : IProjectService
{
    /// <summary>The settings file at the root of each project folder.</summary>
    public const string SettingsFileName = "project.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Keep & and ' readable in a file people may open, rather than writing &.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public IReadOnlyList<ProjectInfo> GetProjects()
    {
        if (!settings.HasUsableNotesRoot)
            return [];

        try
        {
            return EnumerateProjectFolders(settings.NotesRoot!)
                .Select(ReadProject)
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public ProjectFolderSummary Inspect(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
                return new ProjectFolderSummary(0, 0);

            var folders = EnumerateProjectFolders(folder).ToList();
            return new ProjectFolderSummary(
                folders.Count,
                folders.Count(x => !File.Exists(Path.Combine(x.FullName, SettingsFileName))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new ProjectFolderSummary(0, 0);
        }
    }

    public OperationResult CreateProject(string displayName)
    {
        if (!settings.HasUsableNotesRoot)
            return OperationResult.Refused("Choose a notes folder first.");

        displayName = displayName.Trim();
        if (displayName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var folderName = ProjectNaming.Normalize(displayName);
        if (ProjectNaming.GetProjectProblem(folderName) is { } problem)
            return OperationResult.Refused(problem);

        var path = Path.Combine(settings.NotesRoot!, folderName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"A folder named \"{folderName}\" already exists in your notes folder.");

        var created = false;
        try
        {
            Directory.CreateDirectory(path);
            created = true;
            WriteProjectSettings(path, new ProjectSettings { Name = displayName });
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Don't leave a half-made project behind: a folder with no settings file would look
            // like one made outside Jot and be offered for adoption.
            if (created)
                TryRemoveEmptyFolder(path);

            return OperationResult.Refused($"Jot couldn't create the project: {ex.Message}");
        }
    }

    public OperationResult AdoptProject(ProjectInfo project, string? newFolderName)
    {
        var path = project.Path;

        try
        {
            if (File.Exists(Path.Combine(path, SettingsFileName)))
                return OperationResult.Success();

            if (newFolderName is not null && !string.Equals(newFolderName, project.FolderName, StringComparison.Ordinal))
            {
                var normalized = ProjectNaming.Normalize(newFolderName);
                if (ProjectNaming.GetProjectProblem(normalized) is { } problem)
                    return OperationResult.Refused(problem);

                var renamed = FolderRename.Move(path, Path.Combine(Path.GetDirectoryName(path)!, normalized), "your notes folder");
                if (!renamed.Succeeded)
                    return renamed;

                path = Path.Combine(Path.GetDirectoryName(path)!, normalized);
            }

            // The name the folder had when it was found is the project's name, however it is renamed.
            WriteProjectSettings(path, new ProjectSettings { Name = project.FolderName });
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't update \"{project.FolderName}\": {ex.Message}");
        }
    }

    public OperationResult RenameProject(ProjectInfo project, string newName)
    {
        newName = (newName ?? string.Empty).Trim();
        if (newName.Length == 0)
            return OperationResult.Refused("Give the project a name.");

        if (newName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        if (!Directory.Exists(project.Path))
            return OperationResult.Refused("The project's folder no longer exists.");

        var path = Path.Combine(project.Path, SettingsFileName);
        var temp = path + ".jot-tmp";

        try
        {
            // Change only the name, so anything else kept in the file survives.
            var settingsObject = new JsonObject();
            if (File.Exists(path))
            {
                try
                {
                    settingsObject = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                        ?? throw new JsonException("The settings file isn't a JSON object.");
                }
                catch (JsonException)
                {
                    return OperationResult.Refused("The project's settings file can't be read, so Jot hasn't changed it.");
                }
            }

            settingsObject["Name"] = newName;

            // Write beside the file and swap, so a failure part-way never leaves a damaged settings file.
            File.WriteAllText(temp, settingsObject.ToJsonString(JsonOptions));
            File.Move(temp, path, overwrite: true);
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't rename the project: {ex.Message}");
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// The subfolders of a notes folder that count as projects: not hidden, not system, not dot-prefixed, and not the
    /// folders plugins and logs are kept in.
    /// </summary>
    internal static IEnumerable<DirectoryInfo> EnumerateProjectFolders(string notesFolder) =>
        new DirectoryInfo(notesFolder)
            .EnumerateDirectories()
            .Where(x => !x.Name.StartsWith('.') && !x.Attributes.HasFlag(FileAttributes.Hidden) && !x.Attributes.HasFlag(FileAttributes.System)
                && !Plugins.PluginFolders.IsPluginsFolder(x.Name) && !Logging.LogFolder.IsLogsFolder(x.Name));

    private static ProjectInfo ReadProject(DirectoryInfo folder)
    {
        var settingsPath = Path.Combine(folder.FullName, SettingsFileName);
        var isRegistered = File.Exists(settingsPath);
        var name = folder.Name;

        if (isRegistered)
        {
            try
            {
                var read = JsonSerializer.Deserialize<ProjectSettings>(File.ReadAllText(settingsPath));
                if (!string.IsNullOrWhiteSpace(read?.Name))
                    name = read.Name;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // An unreadable file still counts as registered, so it is never overwritten. The folder name stands in.
            }
        }

        return new ProjectInfo(name, folder.Name, folder.FullName, LastModified(folder), isRegistered);
    }

    /// <summary>
    /// The newest change to anything directly inside the folder. Adding the settings file changes the folder's
    /// own time, so that is left out: a folder adopted today should not look as if its notes were.
    /// </summary>
    private static DateTime LastModified(DirectoryInfo folder)
    {
        try
        {
            return folder.EnumerateFileSystemInfos()
                .Where(x => !string.Equals(x.Name, SettingsFileName, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.LastWriteTime)
                .DefaultIfEmpty(folder.CreationTime)
                .Max();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return folder.LastWriteTime;
        }
    }

    private static void WriteProjectSettings(string folder, ProjectSettings projectSettings) =>
        File.WriteAllText(Path.Combine(folder, SettingsFileName), JsonSerializer.Serialize(projectSettings, JsonOptions));

    private static void TryRemoveEmptyFolder(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done; the folder will be offered for adoption next time.
        }
    }
}
