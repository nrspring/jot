using System.Text.Json;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;

namespace Jot.App.Support.Services;

public sealed class PluginRemovals(IAppConfig config, IPluginApprovals approvals, IPluginFolderRemover remover, IAppLog log) : IPluginRemovals
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _lock = new();

    public bool UsesRecycleBin => remover.UsesRecycleBin;

    public string FilePath => Path.Combine(config.DataLocation, "pending-plugin-removals.json");

    public IReadOnlyList<string> Pending
    {
        get
        {
            lock (_lock)
                return Read();
        }
    }

    public bool AddPending(string folderPath)
    {
        if (!IsPluginFolderPath(folderPath, out var full))
            return false;

        lock (_lock)
        {
            var list = Read();
            if (!list.Contains(full, PathComparer))
                list = [.. list, full];
            return Write(list);
        }
    }

    public void DropPending()
    {
        lock (_lock)
            Write([]);
    }

    public async Task<string?> RemoveNowAsync(string folderPath)
    {
        var problem = await remover.RemoveAsync(folderPath);

        // Forgotten whether or not it could be deleted: a plugin that is still there and no longer allowed is the safe side.
        approvals.Forget(folderPath);

        if (problem is null)
            log.Info($"Plugin folder removed, and its approval forgotten: {folderPath}");
        else
            log.Warning($"Couldn't remove the plugin folder {folderPath}: {problem} Its approval was forgotten.");
        return problem;
    }

    public async Task<IReadOnlyList<PluginRemovalOutcome>> ProcessPendingAsync()
    {
        IReadOnlyList<string> waiting;
        lock (_lock)
            waiting = Read();

        var outcomes = new List<PluginRemovalOutcome>();
        foreach (var folder in waiting)
            outcomes.Add(new PluginRemovalOutcome(folder, await RemoveNowAsync(folder)));

        lock (_lock)
            Write([]);
        return outcomes;
    }

    /// <summary>
    /// The file is in a folder a program could write to, so what it says is checked before it is believed: only full
    /// paths, each a folder directly inside a <c>plugins</c> folder. The remover checks again before it deletes anything.
    /// </summary>
    private static bool IsPluginFolderPath(string? path, out string full)
    {
        full = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                return false;

            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var parent = Path.GetDirectoryName(full);
            return parent is not null && string.Equals(Path.GetFileName(parent), "plugins", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private List<string> Read()
    {
        try
        {
            if (!File.Exists(FilePath))
                return [];

            var file = JsonSerializer.Deserialize<PendingFile>(File.ReadAllText(FilePath));
            var list = new List<string>();
            foreach (var path in file?.Folders ?? [])
            {
                if (IsPluginFolderPath(path, out var full))
                {
                    if (!list.Contains(full, PathComparer))
                        list.Add(full);
                }
                else
                {
                    log.Warning($"Ignored an entry in the list of plugins to remove that isn't a plugin folder: {path}");
                }
            }

            return list;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning($"Couldn't read the list of plugins to remove ({FilePath}): {ex.Message} Nothing will be removed from it.");
            return [];
        }
    }

    private bool Write(List<string> list)
    {
        try
        {
            if (list.Count == 0)
            {
                if (File.Exists(FilePath))
                    File.Delete(FilePath);
                return true;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            // To a temporary file first, so a failed write never leaves a half-written list.
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new PendingFile { Folders = list }, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log.Warning($"Couldn't save the list of plugins to remove ({FilePath}): {ex.Message}");
            return false;
        }
    }

    private sealed class PendingFile
    {
        public List<string> Folders { get; set; } = [];
    }
}
