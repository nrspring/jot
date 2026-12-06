namespace Jot.Services.Plugins.Interfaces;

/// <summary>
/// What plugins can ask of Jot's window. The services can't reach the screens themselves, so the app implements
/// this. Every method may be called from any thread, so the implementation moves to the UI thread itself, and must
/// not let anything it does there escape.
/// </summary>
public interface IPluginUi
{
    /// <summary>Shows a short message, titled with the plugin's name.</summary>
    void ShowMessage(string pluginName, string message);

    /// <summary>Reads the open project's tree again. Does nothing if no project is open.</summary>
    void RefreshProject();

    /// <summary>
    /// Reads again what is at <paramref name="fullPath"/>, a folder of the open project. Does nothing if no project
    /// is open or the folder isn't inside it.
    /// </summary>
    void RefreshFolder(string fullPath);
}
