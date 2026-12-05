using Jot.Services.Support;

namespace Jot.Services.Settings.Interfaces;

public interface ISettingsService
{
    /// <summary>The parent folder of all projects, or null if none has been chosen yet.</summary>
    string? NotesRoot { get; }

    /// <summary>True when a notes folder is chosen and still exists on disk.</summary>
    bool HasUsableNotesRoot { get; }

    /// <summary>Reads the settings file. A missing or unreadable file means no settings yet.</summary>
    void Load();

    /// <summary>Uses <paramref name="path"/> as the notes folder, creating it if needed, and remembers it.</summary>
    OperationResult SetNotesRoot(string path);

    /// <summary>Writes every setting to <paramref name="path"/> as JSON.</summary>
    OperationResult Export(string path);

    /// <summary>
    /// Replaces the settings with those in the JSON file at <paramref name="path"/> and saves them. A notes
    /// folder that does not exist on this computer is not taken: the current one is kept and the returned
    /// <see cref="OperationResult.Reason"/> says so, on success as well as on refusal.
    /// </summary>
    OperationResult Import(string path);
}
