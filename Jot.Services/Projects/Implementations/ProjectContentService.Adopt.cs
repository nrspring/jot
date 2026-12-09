using System.Text.Json;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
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

            MovedLinks? links = null;
            var foundAt = path;
            if (newFolderName is not null && !string.Equals(newFolderName, originalName, StringComparison.Ordinal))
            {
                var normalized = ProjectNaming.Normalize(newFolderName);
                if (ProjectNaming.GetFolderProblem(normalized) is { } problem)
                    return OperationResult.Refused(problem);

                var target = Path.Combine(Path.GetDirectoryName(path)!, normalized);
                links = MovedLinks.Before(this, projectPath, root);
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

            // After the title is saved, so links that name the folder by it still find it.
            return OperationResult.Success(links?.After((foundAt, path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't update \"{originalName}\": {ex.Message}");
        }
    }
}
