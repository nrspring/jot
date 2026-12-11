namespace Jot.Tests;

/// <summary>
/// A notes folder of its own, with the settings that point at it, all taken away again when disposed. Nothing here touches
/// the real settings or notes of whoever runs the tests.
/// </summary>
public sealed class NotesFolder : IDisposable
{
    readonly Check.TempFolder _temp = new("jot-notes-");

    public NotesFolder()
    {
        Root = Directory.CreateDirectory(_temp.Full("notes")).FullName;
        Config = new TestConfig(Directory.CreateDirectory(_temp.Full("data")).FullName);
        Settings = new SettingsService(Config);
        Settings.SetNotesRoot(Root);
        Projects = new ProjectService(Settings);
    }

    /// <summary>The notes folder: each folder in it is a project.</summary>
    public string Root { get; }

    public TestConfig Config { get; }

    public SettingsService Settings { get; }

    public ProjectService Projects { get; }

    public string Full(string relative) => Path.Combine(Root, relative);

    public string Put(string relative, string text = "x")
    {
        var full = Full(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /// <summary>Makes a project folder with its settings file, and says where it is.</summary>
    public string Project(string folderName, string? displayName = null)
    {
        var folder = Directory.CreateDirectory(Full(folderName)).FullName;
        File.WriteAllText(Path.Combine(folder, "project.json"), "{ \"Name\": \"" + (displayName ?? folderName) + "\" }");
        return folder;
    }

    public void Dispose() => _temp.Dispose();
}
