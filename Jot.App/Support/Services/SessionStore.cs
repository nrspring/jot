using System.Text.Json;
using Jot.Services.Interfaces;
using Jot.Services.Logging;

namespace Jot.App.Support.Services;

/// <summary>How Jot was left, so the next start can look the same.</summary>
/// <param name="NotesRoot">The notes folder the tabs belong to. They are only reopened while it is still the one in use.</param>
/// <param name="Tabs">The tabs, left to right.</param>
/// <param name="Selected">Which tab was active, counting from 0.</param>
/// <param name="Window">Where the window was.</param>
/// <param name="Zoom">How big documents' text was drawn, 1 being the usual size.</param>
/// <param name="Split">The two panes, if the tabs were shown side by side.</param>
public record SessionState(string? NotesRoot, List<TabState>? Tabs, int Selected, WindowPlacement? Window, double? Zoom = null, SplitState? Split = null);

/// <summary>The indices of the left and right tabs in the saved strip.</summary>
public record SplitState(int Left, int Right);

/// <summary>One tab.</summary>
/// <param name="Project">The project's folder name, or null for a new tab that was still on the list of projects.</param>
/// <param name="Document">The open file, relative to the project folder.</param>
/// <param name="Folders">The folders that were open in the file list, relative to the project folder.</param>
/// <param name="Editing">Whether the open file was being edited rather than shown.</param>
public record TabState(string? Project, string? Document = null, List<string>? Folders = null, bool Editing = false);

/// <summary>The window's place. The size and position are those it has when not maximized.</summary>
public record WindowPlacement(bool Maximized, double? Width, double? Height, int? X, int? Y);

public interface ISessionStore
{
    /// <summary>How Jot was left last time, or null if that isn't known.</summary>
    SessionState? Load();

    void Save(SessionState state);
}

/// <summary>
/// Keeps the session in a file of its own beside the settings: it is about this computer's window, so it isn't part of
/// the settings that can be exported. A file that can't be read or written is no more than a fresh start next time.
/// </summary>
public class SessionStore(IAppConfig config, IAppLog log) : ISessionStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private string FilePath => Path.Combine(config.DataLocation, "session.json");

    public SessionState? Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<SessionState>(File.ReadAllText(FilePath), Options) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning($"Couldn't read how Jot was left last time ({FilePath}): {ex.Message}");
            return null;
        }
    }

    public void Save(SessionState state)
    {
        try
        {
            Directory.CreateDirectory(config.DataLocation);

            // Written beside the file and swapped in, so a close that is cut short doesn't leave half a file.
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(state, Options));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Couldn't save how Jot was left ({FilePath}): {ex.Message}");
        }
    }
}
