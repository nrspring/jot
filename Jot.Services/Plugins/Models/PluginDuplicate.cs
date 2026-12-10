namespace Jot.Services.Plugins.Models;

/// <summary>
/// The same plugin installed in two places where one reaches the other: in the notes folder and in a project, say, or in a
/// project and in a folder inside it. The one that reaches furthest is the one used, because it already hears about
/// everything the other would.
/// </summary>
/// <param name="Kept">The copy that is used: the one in the place that is above.</param>
/// <param name="NotUsed">The copy that isn't, in a place the other one reaches. It is not asked about and not loaded.</param>
public sealed record PluginDuplicate(PluginCandidate Kept, PluginCandidate NotUsed)
{
    /// <summary>The plugin's folder name, which is also the name of its DLL and what makes two folders the same plugin.</summary>
    public string Name => Kept.FolderName;

    /// <summary>What to tell the user about the copy that isn't used. <paramref name="notesFolder"/> lets places be given as short names.</summary>
    public string Explain(string? notesFolder)
    {
        var text = $"The same plugin is installed in {Kept.Place.Describe(notesFolder)}, which reaches here too, so that copy is used and this one is not.";
        if (Kept.Version is { } kept && NotUsed.Version is { } other && kept != other)
            text += $" The copy used is version {kept}; this one is version {other}.";

        return text + " Remove this copy if you don't need it.";
    }
}
