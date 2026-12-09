using System.Text.Json;
using System.Text.Json.Nodes;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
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

    public IReadOnlyList<ProjectEntry> StarredFiles(string projectPath)
    {
        if (!TryResolve(projectPath, string.Empty, out var root, out _))
            return [];

        var starred = ReadStarred(root);
        var files = new List<ProjectEntry>();
        foreach (var key in starred.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                // A star on something that has gone, or on a folder, isn't a file to go back to.
                if (!TryResolve(projectPath, key, out _, out var path) || new FileInfo(path) is not { Exists: true } file || IsHidden(file))
                    continue;

                files.Add(EntryOf(file, root, starred));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Listing what is starred is a convenience: what can't be read is left out.
            }
        }

        return files;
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
}
