using Jot.Services.Interfaces;

namespace Jot.App.Support.Services;

public class AppConfig : IAppConfig
{
    public string DataLocation { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jot");

    public string SettingsFilePath => Path.Combine(DataLocation, "settings.json");

    // Documents rather than AppData: these are the user's own files, so they belong where they
    // expect to find, back up and sync them (Documents is redirected into OneDrive on many PCs).
    public string SuggestedNotesRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Jot");
}
