using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.App.Sections.Administration;

/// <summary>One plugin as the Administration list shows it, with everything already turned into text.</summary>
public sealed class PluginRow
{
    /// <param name="info">What was found.</param>
    /// <param name="lastProblem">The latest thing that went wrong when it was called, if anything.</param>
    /// <param name="notesFolder">The notes folder the plugins were looked for under, so its places can be shown relative to it.</param>
    public PluginRow(PluginInfo info, PluginProblem? lastProblem, string? notesFolder)
    {
        Name = info.Name;
        Status = info.Status switch
        {
            PluginStatus.Loaded => "Loaded",
            PluginStatus.Refused => "Refused",
            _ => "Failed",
        };
        IsLoaded = info.Status == PluginStatus.Loaded;

        Where = DescribePlace(info.Place, notesFolder);

        var details = new List<string> { Where };
        if (info.Version is not null)
            details.Add("Version " + info.Version);
        details.Add(info.FolderName);
        Details = string.Join("  ·  ", details);

        // A plugin that didn't load says why; one that did may still have had hooks fail or time out since.
        Problem = info.Error
            ?? (lastProblem is null
                ? null
                : $"Last problem, {lastProblem.When:g}, in {lastProblem.Hook}: {lastProblem.Message}");

        // A plugin that only offers file types or views files has no hooks to list, so it says nothing about them.
        Hooks = info.Status != PluginStatus.Loaded
            ? null
            : info.Hooks.Count > 0
                ? "Hooks: " + string.Join(", ", info.Hooks.Select(x => x.EndsWith("Async", StringComparison.Ordinal) ? x[..^5] : x))
                : info.IsFileTypePlugin || info.IsFileViewerPlugin ? null : "Doesn't override any hooks.";

        FileTypes = info is not { Status: PluginStatus.Loaded, IsFileTypePlugin: true }
            ? null
            : info.FileTypes.Count == 0
                ? "Offers no file types."
                : "File types: " + string.Join(", ", info.FileTypes.Select(x => $"{x.Name} ({x.Extension})"));

        Viewer = info is not { Status: PluginStatus.Loaded, IsFileViewerPlugin: true }
            ? null
            : info.ViewerExtensions.Count == 0
                ? "Views no file types."
                : "File viewer: " + string.Join(", ", info.ViewerExtensions);
    }

    public string Name { get; }

    /// <summary>Loaded, Failed or Refused.</summary>
    public string Status { get; }

    public bool IsLoaded { get; }

    /// <summary>Where it was found: "Notes folder", "Project: work", or "Folder: work\meetings".</summary>
    public string Where { get; }

    /// <summary>Where it was found, then its version and folder.</summary>
    public string Details { get; }

    /// <summary>Why it isn't working, or the latest thing that went wrong. Null if nothing has.</summary>
    public string? Problem { get; }

    /// <summary>The hooks it overrides. Null if it didn't load, or only offers file types.</summary>
    public string? Hooks { get; }

    /// <summary>"File types: Excel workbook (.xlsx)". Null unless it is a file type plugin that loaded.</summary>
    public string? FileTypes { get; }

    /// <summary>"File viewer: .xlsx, .xlsm". Null unless it is a file viewer plugin that loaded.</summary>
    public string? Viewer { get; }

    /// <summary>
    /// A place in words, with projects and folders given as their path from the notes folder (the folder names, since
    /// that is what they are called on disk). A place outside the notes folder is given in full.
    /// </summary>
    internal static string DescribePlace(PluginPlace place, string? notesFolder)
    {
        if (place.Scope == PluginScope.Root)
            return "Notes folder";

        var path = place.Path;
        if (notesFolder is { Length: > 0 })
        {
            var relative = Path.GetRelativePath(notesFolder, place.Path);
            if (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar) && !Path.IsPathRooted(relative))
                path = relative;
        }

        return (place.Scope == PluginScope.Project ? "Project: " : "Folder: ") + path;
    }
}
