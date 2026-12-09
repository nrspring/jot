using System.Text.Json;
using Jot.Services.Interfaces;
using Jot.Services.Logging;

namespace Jot.App.Support.Services;

/// <summary>A file the user opened.</summary>
/// <param name="ProjectPath">The project's folder.</param>
/// <param name="RelativePath">The file, relative to the project folder.</param>
/// <param name="Title">What the file was called when it was opened.</param>
/// <param name="OpenedAt">When it was last opened, as local time.</param>
public sealed record RecentNote(string ProjectPath, string RelativePath, string Title, DateTime OpenedAt);

/// <summary>The files opened most recently, across all projects, newest first.</summary>
public interface IRecentNotes
{
    /// <summary>Notes that a file was opened by the user. It goes to the top of the list.</summary>
    void Opened(string projectPath, string relativePath, string title);

    /// <summary>
    /// The most recently opened files that are still there, newest first.
    /// </summary>
    /// <param name="count">The most to give.</param>
    /// <param name="projectPath">Only the files of this project, or those of every project when null.</param>
    IReadOnlyList<RecentNote> Latest(int count, string? projectPath = null);
}

/// <summary>
/// Keeps the list in a file of its own beside the settings: it is about what this computer's user has been reading, so it
/// isn't part of the settings that can be exported. A file that can't be read or written is no more than an empty list.
/// </summary>
public sealed class RecentNotes(IAppConfig config, IAppLog log) : IRecentNotes
{
    /// <summary>How many are remembered. Files that have gone are skipped when listing, so this is more than is ever shown.</summary>
    private const int Kept = 40;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private List<RecentNote>? _items;

    private string FilePath => Path.Combine(config.DataLocation, "recent.json");

    private List<RecentNote> Items => _items ??= Read();

    public void Opened(string projectPath, string relativePath, string title)
    {
        var item = new RecentNote(projectPath, relativePath, title, DateTime.Now);
        Items.RemoveAll(x => IsSame(x.ProjectPath, x.RelativePath, projectPath, relativePath));
        Items.Insert(0, item);
        if (Items.Count > Kept)
            Items.RemoveRange(Kept, Items.Count - Kept);

        Write();
    }

    public IReadOnlyList<RecentNote> Latest(int count, string? projectPath = null) => Items
        .Where(x => projectPath is null || IsSameFolder(x.ProjectPath, projectPath))
        .Where(x => File.Exists(Path.Combine(x.ProjectPath, x.RelativePath)))
        .Take(count)
        .ToList();

    private static bool IsSame(string projectA, string pathA, string projectB, string pathB) =>
        IsSameFolder(projectA, projectB)
        && string.Equals(pathA.Replace('\\', '/'), pathB.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    private List<RecentNote> Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<RecentNote>>(File.ReadAllText(FilePath), Options) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning($"Couldn't read the list of recently opened files ({FilePath}): {ex.Message}");
            return [];
        }
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(config.DataLocation);

            // Written beside the file and swapped in, so a close that is cut short doesn't leave half a file.
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(Items, Options));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Couldn't save the list of recently opened files ({FilePath}): {ex.Message}");
        }
    }
}
