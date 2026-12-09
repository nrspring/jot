using System.Text.Json;
using Jot.Services.Interfaces;
using Jot.Services.Settings.Interfaces;
using Jot.Services.Settings.Models;
using Jot.Services.Support;

namespace Jot.Services.Settings.Implementations;

public class SettingsService(IAppConfig appConfig) : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private JotSettings _settings = new();

    public string? NotesRoot => _settings.NotesRoot;

    public int OutsideChangeCheckSeconds => ClampSeconds(_settings.OutsideChangeCheckSeconds);

    public TimeSpan OutsideChangeCheckEvery => TimeSpan.FromSeconds(OutsideChangeCheckSeconds);

    private static int ClampSeconds(int seconds) => (int)Math.Clamp(
        seconds,
        ISettingsService.MinOutsideChangeCheck.TotalSeconds,
        ISettingsService.MaxOutsideChangeCheck.TotalSeconds);

    public OperationResult SetOutsideChangeCheckSeconds(int seconds)
    {
        var previous = _settings.OutsideChangeCheckSeconds;
        _settings.OutsideChangeCheckSeconds = ClampSeconds(seconds);
        var saved = Save();
        if (!saved.Succeeded)
            _settings.OutsideChangeCheckSeconds = previous;
        return saved;
    }

    public bool HasUsableNotesRoot =>
        !string.IsNullOrWhiteSpace(_settings.NotesRoot) && Directory.Exists(_settings.NotesRoot);

    public void Load()
    {
        try
        {
            _settings = File.Exists(appConfig.SettingsFilePath)
                ? JsonSerializer.Deserialize<JotSettings>(File.ReadAllText(appConfig.SettingsFilePath)) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged settings file is treated as a first run: the user is asked again.
            _settings = new();
        }
    }

    public OperationResult SetNotesRoot(string path)
    {
        path = path.Trim();
        if (path.Length == 0)
            return OperationResult.Refused("Choose a folder for your notes.");

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(fullPath);

            // Prove the folder can be written to now, rather than failing on the first note.
            var probe = Path.Combine(fullPath, $".jot-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot can't use that folder: {ex.Message}");
        }

        // Change only this setting and write the whole object back, so other settings survive.
        var previous = _settings.NotesRoot;
        _settings.NotesRoot = fullPath;
        var saved = Save();
        if (!saved.Succeeded)
            _settings.NotesRoot = previous;
        return saved;
    }

    public OperationResult Export(string path)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(_settings, JsonOptions));
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't write the file: {ex.Message}");
        }
    }

    public OperationResult Import(string path)
    {
        JotSettings? imported;
        try
        {
            imported = JsonSerializer.Deserialize<JotSettings>(File.ReadAllText(path));
        }
        catch (JsonException)
        {
            return OperationResult.Refused("That file isn't a valid Jot settings file.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't read the file: {ex.Message}");
        }

        if (imported is null)
            return OperationResult.Refused("That file isn't a valid Jot settings file.");

        // The notes folder is a place on one computer, so a file from another machine may name one that
        // is not here. Keep the working folder rather than leave Jot with nowhere to put notes.
        string? note = null;
        if (string.IsNullOrWhiteSpace(imported.NotesRoot))
        {
            imported.NotesRoot = _settings.NotesRoot;
        }
        else if (!Directory.Exists(imported.NotesRoot))
        {
            note = $"The notes folder in the file ({imported.NotesRoot}) doesn't exist on this computer, so the current one was kept.";
            imported.NotesRoot = _settings.NotesRoot;
        }

        var previous = _settings;
        _settings = imported;
        var saved = Save();
        if (!saved.Succeeded)
        {
            _settings = previous;
            return saved;
        }

        return new OperationResult(true, note);
    }

    /// <summary>
    /// Writes every setting to the settings file. It is written beside the file and swapped in, so a write that is cut
    /// short never leaves half a file, which would be read as a first run and lose every setting.
    /// </summary>
    private OperationResult Save()
    {
        var temporary = appConfig.SettingsFilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(appConfig.DataLocation);
            File.WriteAllText(temporary, JsonSerializer.Serialize(_settings, JsonOptions));
            File.Move(temporary, appConfig.SettingsFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return OperationResult.Refused($"Jot couldn't save its settings: {ex.Message}");
        }

        return OperationResult.Success();
    }
}

