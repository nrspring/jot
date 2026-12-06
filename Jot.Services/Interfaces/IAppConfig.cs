namespace Jot.Services.Interfaces;

public interface IAppConfig
{
    /// <summary>The folder Jot keeps its own settings in. Not where the notes go.</summary>
    string DataLocation { get; }

    /// <summary>The settings file inside <see cref="DataLocation"/>.</summary>
    string SettingsFilePath { get; }

    /// <summary>Where to offer to keep the notes the first time Jot runs.</summary>
    string SuggestedNotesRoot { get; }

    /// <summary>The version of Jot that is running.</summary>
    Version Version { get; }
}
