using System.Text.Json;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

internal sealed class PluginApprovals(IAppConfig config, IAppLog log) : IPluginApprovals
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly object _lock = new();
    private Dictionary<string, PluginApproval>? _entries;

    public string FilePath => Path.Combine(config.DataLocation, "approved-plugins.json");

    public ApprovalState StateOf(string folderPath, string? fingerprint)
    {
        var key = KeyOf(folderPath);
        lock (_lock)
        {
            if (key is null || !Entries().TryGetValue(key, out var entry))
                return ApprovalState.New;

            return fingerprint is not null && string.Equals(entry.Fingerprint, fingerprint, StringComparison.Ordinal)
                ? ApprovalState.Approved
                : ApprovalState.Changed;
        }
    }

    public bool IsApproved(string folderPath, string? fingerprint) => StateOf(folderPath, fingerprint) == ApprovalState.Approved;

    public bool Approve(IEnumerable<PluginApproval> approvals)
    {
        lock (_lock)
        {
            var entries = Entries();
            foreach (var approval in approvals)
            {
                if (KeyOf(approval.FolderPath) is { } key && !string.IsNullOrEmpty(approval.Fingerprint))
                    entries[key] = approval with { FolderPath = Path.GetFullPath(approval.FolderPath) };
            }

            return Save(entries);
        }
    }

    public bool Forget(string folderPath)
    {
        var key = KeyOf(folderPath);
        lock (_lock)
        {
            var entries = Entries();
            return key is null || !entries.Remove(key) || Save(entries);
        }
    }

    /// <summary>The list, read from the file the first time it is wanted. A file that can't be read or understood means nothing is allowed.</summary>
    private Dictionary<string, PluginApproval> Entries()
    {
        if (_entries is not null)
            return _entries;

        _entries = new Dictionary<string, PluginApproval>(PathComparer);
        try
        {
            if (!File.Exists(FilePath))
                return _entries;

            var file = JsonSerializer.Deserialize<ApprovalFile>(File.ReadAllText(FilePath));
            foreach (var entry in file?.Plugins ?? [])
            {
                if (entry is { FolderPath.Length: > 0, Fingerprint.Length: > 0 } && KeyOf(entry.FolderPath) is { } key)
                    _entries[key] = entry;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Better to ask about everything again than to trust a list that can't be read.
            _entries.Clear();
            log.Warning($"Couldn't read the list of allowed plugins ({FilePath}): {ex.Message} No plugin counts as allowed.");
        }

        return _entries;
    }

    private bool Save(Dictionary<string, PluginApproval> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            // To a temporary file first, so a failed write never leaves a half-written list.
            var temporary = FilePath + ".tmp";
            var file = new ApprovalFile { Plugins = entries.Values.OrderBy(x => x.FolderPath, PathComparer).ToList() };
            File.WriteAllText(temporary, JsonSerializer.Serialize(file, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log.Warning($"Couldn't save the list of allowed plugins ({FilePath}): {ex.Message}");
            return false;
        }
    }

    /// <summary>A path in one form, so two spellings of one folder are one entry. Null if it isn't a usable path.</summary>
    private static string? KeyOf(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>The file as it is written.</summary>
    private sealed class ApprovalFile
    {
        public List<PluginApproval> Plugins { get; set; } = [];
    }
}
