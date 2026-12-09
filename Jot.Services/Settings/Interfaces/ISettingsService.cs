using Jot.Services.Support;

namespace Jot.Services.Settings.Interfaces;

public interface ISettingsService
{
    /// <summary>The parent folder of all projects, or null if none has been chosen yet.</summary>
    string? NotesRoot { get; }

    /// <summary>True when a notes folder is chosen and still exists on disk.</summary>
    bool HasUsableNotesRoot { get; }

    /// <summary>
    /// How long to wait between looks for changes that other programs have made to the open projects. Never less than
    /// <see cref="MinOutsideChangeCheck"/> or more than <see cref="MaxOutsideChangeCheck"/>, whatever the settings file says.
    /// </summary>
    TimeSpan OutsideChangeCheckEvery { get; }

    /// <summary>The wait between looks in whole seconds, as <see cref="OutsideChangeCheckEvery"/> keeps it.</summary>
    int OutsideChangeCheckSeconds { get; }

    /// <summary>The shortest wait between looks, so that a mistyped setting can't make Jot read the disk all the time.</summary>
    static readonly TimeSpan MinOutsideChangeCheck = TimeSpan.FromSeconds(2);

    /// <summary>The longest wait between looks set in the settings file.</summary>
    static readonly TimeSpan MaxOutsideChangeCheck = TimeSpan.FromMinutes(10);

    /// <summary>Reads the settings file. A missing or unreadable file means no settings yet.</summary>
    void Load();

    /// <summary>Uses <paramref name="path"/> as the notes folder, creating it if needed, and remembers it.</summary>
    OperationResult SetNotesRoot(string path);

    /// <summary>
    /// Remembers how long to wait between looks for changes made by other programs. A value outside the allowed range is
    /// brought to its nearest end. Takes effect at the next look.
    /// </summary>
    OperationResult SetOutsideChangeCheckSeconds(int seconds);

    /// <summary>Writes every setting to <paramref name="path"/> as JSON.</summary>
    OperationResult Export(string path);

    /// <summary>
    /// Replaces the settings with those in the JSON file at <paramref name="path"/> and saves them. A notes
    /// folder that does not exist on this computer is not taken: the current one is kept and the returned
    /// <see cref="OperationResult.Reason"/> says so, on success as well as on refusal.
    /// </summary>
    OperationResult Import(string path);
}
