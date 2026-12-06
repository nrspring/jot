using Jot.Services.Interfaces;
using Jot.Services.Plugins;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Logging;

/// <summary>
/// Where Jot's logs are kept: a <c>logs</c> folder in the notes folder, next to the projects, so they sit with the
/// notes they are about. Until a notes folder is set (a first run, or one that has gone missing) they go in Jot's own
/// data folder instead. It is looked up each time, so a changed notes folder moves the logs with it.
/// </summary>
internal sealed class LogFolder(IAppConfig config, ISettingsService settings)
{
    /// <summary>A folder with this name in the notes folder holds logs. It isn't a project and isn't shown as one.</summary>
    public const string Name = "logs";

    public static bool IsLogsFolder(string folderName) => string.Equals(folderName, Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder the logs are written to. It may not exist yet.</summary>
    public string Path =>
        settings.HasUsableNotesRoot && PluginFolders.NormalizeNotesRoot(settings.NotesRoot) is { } notes
            ? System.IO.Path.Combine(notes, Name)
            : System.IO.Path.Combine(config.DataLocation, Name);
}
