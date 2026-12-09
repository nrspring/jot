using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.App.MainWindow;

/// <summary>
/// The right of the footer, which is where Jot says things about plugins: that it is waiting for one (with a spinner,
/// and a way to stop waiting), what Jot has to say about one that was too slow, and what plugins say themselves. What
/// is said goes away by itself after a while.
/// </summary>
public sealed partial class PluginStatusViewModel : ObservableObject
{
    private static readonly TimeSpan MessageFor = TimeSpan.FromSeconds(12);

    private readonly DispatcherTimer _clear = new() { Interval = MessageFor };
    private PluginWait? _wait;
    private string? _message;
    private bool _messageIsWarning;

    public PluginStatusViewModel(IPluginActivity activity)
    {
        _clear.Tick += (_, _) =>
        {
            _clear.Stop();
            _message = null;
            Refresh();
        };

        activity.WaitChanged += wait => OnUiThread(() =>
        {
            _wait = wait;
            Refresh();
        });
        activity.Noticed += notice => ShowMessage(notice.Message, isWarning: true);
    }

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

    /// <summary>Says something, for a while. It may be called from any thread.</summary>
    public void ShowMessage(string message, bool isWarning = false) => OnUiThread(() =>
    {
        _message = message;
        _messageIsWarning = isWarning;
        _clear.Stop();
        _clear.Start();
        Refresh();
    });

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
        else
        {
            Text = _message ?? string.Empty;
            IsBusy = false;
            CanSkip = false;
            IsWarning = _message is not null && _messageIsWarning;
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
