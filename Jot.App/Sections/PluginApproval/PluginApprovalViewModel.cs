using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.App.Support.Services;
using Jot.Services.Plugins.Models;

namespace Jot.App.Sections.PluginApproval;

/// <summary>What the user decided, for the plugins they were asked about.</summary>
/// <param name="Allowed">Load these now, and remember them.</param>
/// <param name="NotNow">Leave these out of this run; ask again next launch.</param>
/// <param name="Removed">Their folders are gone.</param>
public sealed record PluginApprovalResult(
    IReadOnlyList<PluginCandidate> Allowed,
    IReadOnlyList<PluginCandidate> NotNow,
    IReadOnlyList<PluginCandidate> Removed);

/// <summary>Where the popup is.</summary>
public enum PluginApprovalStep
{
    /// <summary>The cards, with a choice on each.</summary>
    Choose,

    /// <summary>Remove was chosen: the folders are listed, and nothing is deleted until the user says so.</summary>
    Confirm,

    /// <summary>Some folders couldn't be removed: says which, and that those are treated as Not now.</summary>
    Report,
}

/// <summary>
/// The popup shown at start-up for plugins nobody has said yes to. It decides nothing by itself: every plugin starts as
/// Not now, and closing it any way but Continue leaves them that way.
/// </summary>
public sealed partial class PluginApprovalViewModel : ObservableObject
{
    /// <summary>The warning, in full, as the spec words it.</summary>
    public const string Warning = "Plugins are not sandboxed. A plugin is program code that runs inside Jot with the same access to your files and your computer that you have: it can read, change or delete anything you can, and use the network. Only use plugins you really, really trust.";

    public const string SentWarning = "A plugin that arrived inside a project or folder someone sent you, or that you copied or cloned, runs with your access as soon as you allow it.";

    private readonly IPluginFolderRemover _remover;

    public PluginApprovalViewModel(IEnumerable<PluginCandidate> pending, string? notesFolder, IPluginFolderRemover remover)
    {
        _remover = remover;
        Cards = new ObservableCollection<PluginApprovalCard>(pending.Select(x => new PluginApprovalCard(x, notesFolder)));
        foreach (var card in Cards)
            card.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PluginApprovalCard.Choice))
                    OnPropertyChanged(nameof(ContinueText));
            };
    }

    public ObservableCollection<PluginApprovalCard> Cards { get; }

    public string Heading => Cards.Count == 1 ? "A new plugin was found" : "New plugins found";

    public string Intro => Cards.Count == 1
        ? "Jot found a plugin nobody has said yes to. It hasn't been run. Choose what to do with it."
        : $"Jot found {Cards.Count} plugins nobody has said yes to. None has been run. Choose what to do with each.";

    public string FileNote => "You are asked again next launch about any plugin you don't allow, and about any you allowed that has changed since.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosing), nameof(IsConfirming), nameof(IsReporting))]
    private PluginApprovalStep step = PluginApprovalStep.Choose;

    public bool IsChoosing => Step == PluginApprovalStep.Choose;

    public bool IsConfirming => Step == PluginApprovalStep.Confirm;

    public bool IsReporting => Step == PluginApprovalStep.Report;

    /// <summary>True while folders are being removed, when nothing else can be pressed.</summary>
    [ObservableProperty]
    private bool isBusy;

    /// <summary>The cards marked Remove.</summary>
    public IReadOnlyList<PluginApprovalCard> ToRemove => Cards.Where(x => x.Choice == PluginChoice.Remove).ToList();

    /// <summary>Cards whose folder couldn't be removed.</summary>
    public IReadOnlyList<PluginApprovalCard> CouldNotRemove => Cards.Where(x => x.RemoveProblem is not null).ToList();

    /// <summary>"Continue", or what it will do if something is marked Remove.</summary>
    public string ContinueText => ToRemove.Count > 0 ? "Continue…" : "Continue";

    public string ConfirmHeading => ToRemove.Count == 1 ? "Delete this plugin?" : $"Delete these {ToRemove.Count} plugins?";

    public string ConfirmNote => _remover.UsesRecycleBin
        ? "The folders go to the Recycle Bin, so you can put them back from there."
        : "This system has no Recycle Bin Jot can use: the folders are deleted for good.";

    public string DeleteText => _remover.UsesRecycleBin ? "Move to Recycle Bin" : "Delete";

    /// <summary>The decision, once there is one. Null while the popup is open.</summary>
    public PluginApprovalResult? Result { get; private set; }

    /// <summary>Raised once <see cref="Result"/> is set, so the window can close.</summary>
    public event EventHandler? Finished;

    /// <summary>Carries out the choices, after asking about the folders that would be deleted.</summary>
    [RelayCommand]
    private void Continue()
    {
        if (ToRemove.Count > 0)
        {
            OnPropertyChanged(nameof(ToRemove));
            OnPropertyChanged(nameof(ConfirmHeading));
            Step = PluginApprovalStep.Confirm;
            return;
        }

        Finish();
    }

    [RelayCommand]
    private void Back() => Step = PluginApprovalStep.Choose;

    /// <summary>Removes the folders, then finishes. One that can't be removed is told to the user and treated as Not now.</summary>
    [RelayCommand]
    private async Task DeleteAsync()
    {
        IsBusy = true;
        foreach (var card in ToRemove)
        {
            var problem = await _remover.RemoveAsync(card.FolderPath);
            if (problem is null)
            {
                card.WasRemoved = true;
                continue;
            }

            card.RemoveProblem = problem;
            card.Choice = PluginChoice.NotNow;
        }

        IsBusy = false;

        if (CouldNotRemove.Count > 0)
        {
            OnPropertyChanged(nameof(CouldNotRemove));
            Step = PluginApprovalStep.Report;
            return;
        }

        Finish();
    }

    /// <summary>The report's one button.</summary>
    [RelayCommand]
    private void Finish()
    {
        if (Result is not null)
            return;

        // Allowed only counts for a plugin that can be allowed; a removed one is one whose folder really went, and
        // everything else is Not now.
        var allowed = Cards.Where(x => x is { Choice: PluginChoice.Allow, CanAllow: true, WasRemoved: false }).ToList();
        Result = new PluginApprovalResult(
            allowed.Select(x => x.Candidate).ToList(),
            Cards.Where(x => !x.WasRemoved && !allowed.Contains(x)).Select(x => x.Candidate).ToList(),
            Cards.Where(x => x.WasRemoved).Select(x => x.Candidate).ToList());
        Finished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Closing the window, Escape and the title bar's close button: Not now for every plugin, whatever was picked, and
    /// nothing is deleted. Does nothing if a decision was already made.
    /// </summary>
    public void Decline()
    {
        if (Result is not null)
            return;

        Result = new PluginApprovalResult(
            [],
            Cards.Where(x => !x.WasRemoved).Select(x => x.Candidate).ToList(),
            Cards.Where(x => x.WasRemoved).Select(x => x.Candidate).ToList());
        Finished?.Invoke(this, EventArgs.Empty);
    }
}
