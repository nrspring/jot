using Jot.Services.Interfaces;

namespace Jot.App.Support.Services;

public class AppConfig : IAppConfig
{
    /// <summary>Set this environment variable to keep Jot's settings somewhere else, such as for a test copy.</summary>
    public const string DataLocationVariable = "JOT_DATA_DIR";

    public string DataLocation { get; } = Environment.GetEnvironmentVariable(DataLocationVariable) is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jot");

    public string SettingsFilePath => Path.Combine(DataLocation, "settings.json");

    // Documents rather than AppData: these are the user's own files, so they belong where they
    // expect to find, back up and sync them (Documents is redirected into OneDrive on many PCs).
    public string SuggestedNotesRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Jot");
}
