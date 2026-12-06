namespace Jot.Plugins;

/// <summary>
/// What Jot offers a plugin. Handed over once, in <see cref="IJotPlugin.InitializeAsync"/>. A plugin does its own
/// work, such as writing its own files, and uses this only for what it can't do itself.
/// </summary>
public interface IJotHost
{
    /// <summary>The folder holding the projects.</summary>
    string NotesRoot { get; }

    /// <summary>Jot's own settings folder.</summary>
    string DataFolder { get; }

    /// <summary>This plugin's folder. A good place for the plugin's own config and state.</summary>
    string PluginFolder { get; }

    /// <summary>Where this plugin was found: the notes folder, a project, or a folder inside a project.</summary>
    PluginScope Scope { get; }

    /// <summary>
    /// The folder this plugin's <c>plugins</c> folder is in, and so the folder it hears about. For a root plugin
    /// this is <see cref="NotesRoot"/>; for the other two it is the project folder or the folder.
    /// </summary>
    string ScopePath { get; }

    /// <summary>Writes to Jot's plugin log, <c>plugins.log</c> in the logs folder, marked as coming from this plugin.</summary>
    IPluginLogger Log { get; }

    /// <summary>The version of Jot that loaded the plugin.</summary>
    Version JotVersion { get; }

    /// <summary>Shows a short message in Jot. Safe to call from any thread.</summary>
    void Notify(string message);

    /// <summary>
    /// Re-reads the open project's folder tree, so files the plugin just made or changed appear. Does nothing if
    /// no project is open. Safe to call from any thread.
    /// </summary>
    void RefreshProject();

    /// <summary>
    /// Re-reads one folder of the open project. Does nothing if the folder isn't inside the open project.
    /// Safe to call from any thread.
    /// </summary>
    /// <param name="fullPath">The folder's full path.</param>
    void RefreshFolder(string fullPath);
}
