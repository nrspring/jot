using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.App.Sections.Administration;

/// <summary>What a row asks of the page when its Remove, Cancel or confirming button is pressed.</summary>
public interface IPluginRowHost
{
    /// <summary>The Remove button: asks the user to confirm. Only one row asks at a time.</summary>
    void BeginRemove(PluginRow row);

    /// <summary>The confirmation's Cancel: nothing changes.</summary>
    void CancelRemove(PluginRow row);

    /// <summary>The confirmation's button: removes the folder now, or restarts Jot to remove it.</summary>
    Task ConfirmRemoveAsync(PluginRow row);
}

/// <summary>One plugin as the Administration list shows it, with everything already turned into text.</summary>
public sealed partial class PluginRow : ObservableObject
{
    private readonly IPluginRowHost? _host;

    /// <param name="info">What was found.</param>
    /// <param name="lastProblem">The latest thing that went wrong when it was called, if anything.</param>
    /// <param name="notesFolder">The notes folder the plugins were looked for under, so its places can be shown relative to it.</param>
    /// <param name="nameRepeats">True if another row has the same plugin name, so this one's title says where it is.</param>
    /// <param name="usesRecycleBin">Whether Remove can be taken back from the Recycle Bin, as its confirmation says.</param>
    /// <param name="host">What the buttons call. Without one they do nothing.</param>
    public PluginRow(PluginInfo info, PluginProblem? lastProblem, string? notesFolder, bool nameRepeats = false, bool usesRecycleBin = true, IPluginRowHost? host = null)
    {
        _host = host;
        Name = info.Name;
        FolderPath = info.FolderPath;
        Status = info.Status switch
        {
            PluginStatus.Loaded => "Loaded",
            PluginStatus.Refused => "Refused",
            PluginStatus.NotAllowed => "Not allowed",
            _ => "Failed",
        };
        IsLoaded = info.Status == PluginStatus.Loaded;
        IsNotAllowed = info.Status == PluginStatus.NotAllowed;

        Where = DescribePlace(info.Place, notesFolder);

        // The same plugin can be installed in several places, each its own plugin: the heading says which.
        Title = nameRepeats ? $"{info.Name} ({Where})" : info.Name;

        // A plugin Jot has loaded has its DLLs locked until Jot closes, so removing it takes a restart. One that was never
        // loaded (not allowed, refused) has nothing open. Failed counts as loaded: it may have got as far as loading.
        NeedsRestartToRemove = info.Status is PluginStatus.Loaded or PluginStatus.Failed;
        ConfirmQuestion = $"Remove {Title}?";
        ConfirmFate = usesRecycleBin
            ? "Jot moves this plugin's folder to the Recycle Bin."
            : "Jot deletes this plugin's folder for good. There is no Recycle Bin it can use.";
        ConfirmReset = "Jot also forgets that it was allowed. If a plugin is put in this place again, Jot asks about it again.";
        ConfirmRestart = NeedsRestartToRemove
            ? "This plugin is running, so Jot has to restart to remove it. It closes the way it does when you close it, and opens again."
            : null;
        ConfirmButton = NeedsRestartToRemove ? "Restart and remove" : "Remove";
        BusyText = NeedsRestartToRemove ? "Restarting Jot to remove this plugin…" : "Removing…";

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
                : info.IsFileTypePlugin || info.IsFileViewerPlugin || info.IsTextFormatPlugin ? null : "Doesn't override any hooks.";

        FileTypes = info is not { Status: PluginStatus.Loaded, IsFileTypePlugin: true }
            ? null
            : info.FileTypes.Count == 0
                ? "Offers no file types."
                : "File types: " + string.Join(", ", info.FileTypes.Select(x => $"{x.Name} ({x.Extension})"));

        var viewer = info is not { Status: PluginStatus.Loaded, IsFileViewerPlugin: true }
            ? null
            : info.ViewerExtensions.Count == 0
                ? "Views no file types."
                : "File viewer: " + string.Join(", ", info.ViewerExtensions);
        var text = info is not { Status: PluginStatus.Loaded, IsTextFormatPlugin: true }
            ? null
            : info.TextExtensions.Count == 0
                ? "Lists no text formats."
                : "Text formats: " + string.Join(", ", info.TextExtensions);
        Viewer = viewer is null ? text : text is null ? viewer : viewer + "\n" + text;
    }

    /// <summary>The plugin's own name, or its folder's if it never got far enough to say.</summary>
    public string Name { get; }

    /// <summary>What the row's heading says: the name, and where it is too if another row has the same name.</summary>
    public string Title { get; }

    /// <summary>The plugin's folder as a full path, so installations of one plugin can be told apart.</summary>
    public string FolderPath { get; }

    /// <summary>True for a plugin that is running (or failed after it began): removing it takes a restart.</summary>
    public bool NeedsRestartToRemove { get; }

    public string ConfirmQuestion { get; }

    public string ConfirmFate { get; }

    public string ConfirmReset { get; }

    /// <summary>Why Jot has to restart. Null if it doesn't.</summary>
    public string? ConfirmRestart { get; }

    /// <summary>"Remove", or "Restart and remove".</summary>
    public string ConfirmButton { get; }

    /// <summary>What the row says while it is being removed.</summary>
    public string BusyText { get; }

    /// <summary>True while the row asks "Remove this plugin?".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemove))]
    private bool isConfirmingRemove;

    /// <summary>True while the folder is being removed, or Jot is restarting to remove it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemove))]
    private bool isBusy;

    /// <summary>Why the folder couldn't be removed. Null if nothing has gone wrong.</summary>
    [ObservableProperty]
    private string? removeProblem;

    /// <summary>True when the Remove button is offered.</summary>
    public bool CanRemove => !IsConfirmingRemove && !IsBusy;

    [RelayCommand]
    private void Remove() => _host?.BeginRemove(this);

    [RelayCommand]
    private void CancelRemove() => _host?.CancelRemove(this);

    [RelayCommand]
    private Task ConfirmRemove() => _host?.ConfirmRemoveAsync(this) ?? Task.CompletedTask;

    /// <summary>Loaded, Failed, Refused or Not allowed.</summary>
    public string Status { get; }

    public bool IsLoaded { get; }

    /// <summary>True for a plugin the user didn't allow at start-up: not a fault, so it isn't shown as one.</summary>
    public bool IsNotAllowed { get; }

    /// <summary>True for a plugin that failed or was refused: its status is shown as an error.</summary>
    public bool ProblemIsErrorStatus => !IsLoaded && !IsNotAllowed;

    /// <summary>True if there is a problem to show and it is a fault.</summary>
    public bool ProblemShownAsError => Problem is { Length: > 0 } && !IsNotAllowed;

    /// <summary>True if the text is an explanation, not a fault: why the plugin wasn't allowed.</summary>
    public bool ProblemShownAsNote => Problem is { Length: > 0 } && IsNotAllowed;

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
