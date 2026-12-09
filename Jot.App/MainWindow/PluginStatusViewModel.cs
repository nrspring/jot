using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.App.MainWindow;

/// <summary>One thing a plugin did or said, as listed when the user points at the footer.</summary>
/// <param name="When">When Jot heard about it.</param>
/// <param name="Plugin">The plugin.</param>
/// <param name="What">What it did.</param>
public sealed record PluginStatusEntry(DateTime When, string Plugin, string What)
{
    /// <summary>The time of day, for the list.</summary>
    public string Time => When.ToString("HH:mm:ss");
}

/// <summary>
/// The right of the footer, which is where Jot says things about plugins. In order of importance it shows: that Jot is
/// waiting for a plugin (with a spinner, and a way to stop waiting); something Jot has to say about a plugin that was
/// too slow, for a while; and otherwise the latest thing a plugin reported doing. Pointing at it lists everything
/// plugins have done this session, newest first.
/// </summary>
public sealed partial class PluginStatusViewModel : ObservableObject
{
    private static readonly TimeSpan MessageFor = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ListStaysFor = TimeSpan.FromMilliseconds(300);

    /// <summary>The most that are kept. A session that does more than this forgets its oldest.</summary>
    public const int Longest = 1000;

    private readonly DispatcherTimer _clear = new() { Interval = MessageFor };
    private readonly DispatcherTimer _closeList = new() { Interval = ListStaysFor };
    private PluginWait? _wait;
    private string? _message;
    private PluginStatusEntry? _latest;

    public PluginStatusViewModel(IPluginActivity activity)
    {
        _clear.Tick += (_, _) =>
        {
            _clear.Stop();
            _message = null;
            Refresh();
        };

        _closeList.Tick += (_, _) =>
        {
            _closeList.Stop();
            IsListOpen = false;
        };

        activity.WaitChanged += wait => OnUiThread(() =>
        {
            _wait = wait;
            Refresh();
        });
        activity.Noticed += notice => ShowMessage(notice.Message, isWarning: true);
        activity.Reported += report => Record(report.PluginName, report.What, report.When);
    }

    /// <summary>Everything plugins did this session, the latest first.</summary>
    public ObservableCollection<PluginStatusEntry> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    /// <summary>What the footer says. Empty when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    private string text = string.Empty;

    public bool HasText => Text.Length > 0;

    /// <summary>True while Jot is waiting for a plugin, when a spinner is shown.</summary>
    [ObservableProperty]
    private bool isBusy;

    /// <summary>True when the user can stop waiting.</summary>
    [ObservableProperty]
    private bool canSkip;

    /// <summary>True for something that went wrong, which is drawn to be noticed.</summary>
    [ObservableProperty]
    private bool isWarning;

    /// <summary>True while the list of what plugins did is showing.</summary>
    [ObservableProperty]
    private bool isListOpen;

    /// <summary>
    /// A plugin did something, or said something. It goes at the top of the list, and is what the footer shows until
    /// something newer comes. It may be called from any thread.
    /// </summary>
    public void Record(string plugin, string what, DateTime? when = null) => OnUiThread(() =>
    {
        var entry = new PluginStatusEntry(when ?? DateTime.Now, plugin, what);
        History.Insert(0, entry);
        while (History.Count > Longest)
            History.RemoveAt(History.Count - 1);

        _latest = entry;
        OnPropertyChanged(nameof(HasHistory));
        Refresh();
    });

    /// <summary>Says something for a while, over what the footer usually shows. It may be called from any thread.</summary>
    public void ShowMessage(string message, bool isWarning = false) => OnUiThread(() =>
    {
        _message = message;
        _messageIsWarning = isWarning;
        _clear.Stop();
        _clear.Start();
        Refresh();
    });

    private bool _messageIsWarning;

    /// <summary>The pointer is over the footer's plugin area or its list: show the list, if there is anything in it.</summary>
    public void PointerEntered()
    {
        _closeList.Stop();
        if (HasHistory)
            IsListOpen = true;
    }

    /// <summary>The pointer left. The list stays a moment, so the pointer can cross from the footer into it.</summary>
    public void PointerLeft()
    {
        _closeList.Stop();
        _closeList.Start();
    }

    /// <summary>Stops waiting for the plugin Jot is waiting for: the action goes ahead.</summary>
    [RelayCommand]
    private void Skip() => _wait?.Skip();

    private void Refresh()
    {
        if (_wait is { } wait)
        {
            Text = wait.Text;
            IsBusy = true;
            CanSkip = true;
            IsWarning = false;
        }
        else if (_message is not null)
        {
            Text = _message;
            IsBusy = false;
            CanSkip = false;
            IsWarning = _messageIsWarning;
        }
        else
        {
            Text = _latest is { } latest ? $"{latest.Plugin}: {latest.What}" : string.Empty;
            IsBusy = false;
            CanSkip = false;
            IsWarning = false;
        }
    }

    private static void OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }
}
