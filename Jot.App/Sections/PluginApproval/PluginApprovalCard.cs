using CommunityToolkit.Mvvm.ComponentModel;
using Jot.App.Sections.Administration;
using Jot.Services.Plugins.Models;

namespace Jot.App.Sections.PluginApproval;

/// <summary>What the user wants done with one plugin.</summary>
public enum PluginChoice
{
    /// <summary>Don't load it this time; ask again next launch. The default.</summary>
    NotNow,

    /// <summary>Load it now and remember.</summary>
    Allow,

    /// <summary>Delete its folder.</summary>
    Remove,
}

/// <summary>One plugin in the approval popup: what Jot knows about it without having run it, and the user's choice.</summary>
public sealed partial class PluginApprovalCard : ObservableObject
{
    public PluginApprovalCard(PluginCandidate candidate, string? notesFolder)
    {
        Candidate = candidate;
        Title = candidate.FolderName;
        IsChanged = candidate.State == ApprovalState.Changed;
        StateText = IsChanged ? "Changed since you last allowed it" : "New";
        Where = PluginRow.DescribePlace(candidate.Place, notesFolder);
        Details = string.Join("  ·  ", new[]
        {
            Where,
            candidate.Version is null ? null : "Version " + candidate.Version,
            candidate.CanBeAllowed ? $"{Files(candidate.FileCount)}, {Size(candidate.TotalBytes)}" : null,
        }.Where(x => x is not null));
        FolderPath = candidate.FolderPath;
        CanAllow = candidate.CanBeAllowed;
        Note = CanAllow ? null : "Jot couldn't read all of this plugin's files, so it can't say what the plugin would run. It can't be allowed.";
    }

    public PluginCandidate Candidate { get; }

    /// <summary>The folder's name. The plugin's own name isn't known until it runs.</summary>
    public string Title { get; }

    /// <summary>"New", or "Changed since you last allowed it".</summary>
    public string StateText { get; }

    public bool IsChanged { get; }

    /// <summary>"Notes folder", "Project: work" or "Folder: work\meetings".</summary>
    public string Where { get; }

    /// <summary>Where it is, its version, how many files and how big.</summary>
    public string Details { get; }

    public string FolderPath { get; }

    /// <summary>False if its files couldn't be read: there is nothing Jot could vouch for.</summary>
    public bool CanAllow { get; }

    /// <summary>Why it can't be allowed, if it can't.</summary>
    public string? Note { get; }

    /// <summary>What happened when Remove was tried and failed, shown on the card afterwards.</summary>
    [ObservableProperty]
    private string? removeProblem;

    /// <summary>True once its folder has really been removed.</summary>
    public bool WasRemoved { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllow), nameof(IsNotNow), nameof(IsRemove))]
    private PluginChoice choice = PluginChoice.NotNow;

    // The radio buttons bind to these. A radio button reports false when another one is picked: that changes nothing.
    public bool IsAllow
    {
        get => Choice == PluginChoice.Allow;
        set { if (value && CanAllow) Choice = PluginChoice.Allow; }
    }

    public bool IsNotNow
    {
        get => Choice == PluginChoice.NotNow;
        set { if (value) Choice = PluginChoice.NotNow; }
    }

    public bool IsRemove
    {
        get => Choice == PluginChoice.Remove;
        set { if (value) Choice = PluginChoice.Remove; }
    }

    private static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

    internal static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.#} MB",
    };
}
