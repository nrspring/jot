using Jot.Plugins;

namespace Jot.Services.Plugins.Models;

/// <summary>How far a plugin got when Jot looked for it.</summary>
public enum PluginStatus
{
    /// <summary>Made, and being called.</summary>
    Loaded,

    /// <summary>Couldn't be loaded: not a .NET assembly, a missing dependency, a constructor that threw, and the like.</summary>
    Failed,

    /// <summary>Loadable, but built for a version of the plugin contract that this Jot doesn't support.</summary>
    Refused,

    /// <summary>Looked loadable, but the user hasn't allowed it (this time), so none of its code was run.</summary>
    NotAllowed,

    /// <summary>The same plugin is installed in a place above this one, which reaches here too, so that copy is used and this one is not.</summary>
    NotUsed,
}

/// <summary>What Jot found for a plugin, as shown in Administration.</summary>
/// <param name="FolderPath">The plugin's own folder, <c>…\plugins\Name</c>. This is what tells two plugins apart: names can repeat.</param>
/// <param name="Name">The plugin's own name, or the folder name if it never got far enough to ask.</param>
/// <param name="Version">The version of the plugin's DLL, if it could be read.</param>
/// <param name="Status">How far it got.</param>
/// <param name="Error">Why it didn't load, or null if it did.</param>
/// <param name="Hooks">The hooks the plugin overrides, by name, such as <c>NoteSavingAsync</c>. Empty if it didn't load.</param>
/// <param name="FileTypes">The kinds of file a file type plugin offers, once it has started. Empty for any other plugin, or if it failed.</param>
/// <param name="Place">Where it was found, which decides what it hears about.</param>
public sealed record PluginInfo(
    string FolderPath,
    string Name,
    Version? Version,
    PluginStatus Status,
    string? Error,
    IReadOnlyList<string> Hooks,
    IReadOnlyList<NewFileType> FileTypes,
    PluginPlace Place)
{
    /// <summary>True if the plugin's class implements <c>IFileTypePlugin</c>, whether or not it kept any file types.</summary>
    public bool IsFileTypePlugin { get; init; }

    /// <summary>True if the plugin's class implements <c>IFileViewerPlugin</c>, whether or not it kept any extensions.</summary>
    public bool IsFileViewerPlugin { get; init; }

    /// <summary>The extensions a file viewer plugin shows, once it has started, in lower case with their dots. Empty for any other plugin, or if it failed.</summary>
    public IReadOnlyList<string> ViewerExtensions { get; init; } = [];

    /// <summary>True if the plugin's class implements <c>ITextFormatPlugin</c>, whether or not it kept any extensions.</summary>
    public bool IsTextFormatPlugin { get; init; }

    /// <summary>The extensions a text format plugin says are text, once it has started, in lower case with their dots. Empty for any other plugin, or if it failed.</summary>
    public IReadOnlyList<string> TextExtensions { get; init; } = [];

    /// <summary>The plugin's folder name, which is also the name of its DLL.</summary>
    public string FolderName => Path.GetFileName(FolderPath);
}
