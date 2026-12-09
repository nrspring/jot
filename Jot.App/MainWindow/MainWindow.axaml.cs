using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Jot.App.Support.Services;

namespace Jot.App.MainWindow;

public partial class MainWindow : Window
{
    /// <summary>True once the open page has been asked, so closing can go ahead.</summary>
    private bool _closeApproved;

    /// <summary>True after a close was held back because the page couldn't save. A second close goes ahead anyway.</summary>
    private bool _closeHeldBack;

    // The window's place when it isn't maximized or minimized, which is what it goes back to.
    private bool _maximized = true;
    private Size? _size;
    private PixelPoint? _position;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Jot - {VersionInfo.VERSION}";

        // Heard before whatever has the cursor, such as the editor.
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        PositionChanged += (_, _) => NotePlacementSoon();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == ClientSizeProperty)
                NotePlacementSoon();
        };
    }

    // The footer's plugin area and the list that opens above it count as one place to point at.
    private void OnPluginStatusEntered(object? sender, PointerEventArgs e) =>
        (DataContext as MainWindowViewModel)?.PluginStatus.PointerEntered();

    private void OnPluginStatusExited(object? sender, PointerEventArgs e) =>
        (DataContext as MainWindowViewModel)?.PluginStatus.PointerLeft();

    /// <summary>
    /// The shortcuts that work anywhere in the window. They are listed in <see cref="ShortcutHelp"/>, which is what the footer's
    /// help button shows. Those that belong to a project (editing, going to a file, renaming) are the project page's own.
    /// </summary>
    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            return;

        var command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None)
            viewModel.ToggleShortcuts();
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && viewModel.IsShortcutsOpen)
            viewModel.IsShortcutsOpen = false;
        else if (!command)
            return;
        else if (e.Key == Key.F && shift)
            _ = viewModel.Search();
        else if (e.Key == Key.T && !shift)
            _ = viewModel.NewTabShortcut();
        else if (e.Key == Key.W && !shift)
            _ = viewModel.CloseTabShortcut();
        else if (e.Key == Key.Tab)
            viewModel.CycleTabShortcut(forward: !shift);
        else if (e.Key is Key.PageDown or Key.PageUp && !shift)
            viewModel.CycleTabShortcut(forward: e.Key == Key.PageDown);
        else
            return;

        e.Handled = true;
    }

    // Posted, because a window being maximized reports its new size before it reports that it is maximized.
    private void NotePlacementSoon() => Dispatcher.UIThread.Post(NotePlacement);

    private void NotePlacement()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
            return;

        _maximized = WindowState != WindowState.Normal;
        if (_maximized)
            return;

        _size = ClientSize;
        _position = Position;
    }

    /// <summary>Where the window is now, to be put back next time.</summary>
    public WindowPlacement Placement
    {
        get
        {
            NotePlacement();
            return new WindowPlacement(_maximized, _size?.Width, _size?.Height, _position?.X, _position?.Y);
        }
    }

    /// <summary>Puts the window where it was left. Call before it is shown. With nothing saved it opens maximized.</summary>
    public void RestorePlacement(WindowPlacement? saved)
    {
        if (saved is null)
            return;

        _maximized = saved.Maximized;
        if (saved is { Width: { } width, Height: { } height } && width >= MinWidth && height >= MinHeight)
        {
            Width = width;
            Height = height;
            _size = new Size(width, height);
        }

        // Only a place that is still on a screen: the one it was on may have been unplugged.
        if (saved is { X: { } x, Y: { } y } && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(x + 100, y + 20))))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            _position = new PixelPoint(x, y);
            Position = _position.Value;
        }

        WindowState = saved.Maximized ? WindowState.Maximized : WindowState.Normal;
    }

    // Closing the window is leaving the page too, so the page gets the same chance to save as when navigating away.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (_closeApproved || e.Cancel || DataContext is not MainWindowViewModel viewModel)
            return;

        // The questions are asked asynchronously, so hold the window open until they are answered.
        e.Cancel = true;
        _ = CloseWhenReadyAsync(viewModel);
    }

    private async Task CloseWhenReadyAsync(MainWindowViewModel viewModel)
    {
        var allowed = viewModel.CurrentViewModel is not { } page || await page.CanNavigateAwayAsync();

        // If the page couldn't save, stay open once so the reason on the page is seen. Closing again leaves anyway:
        // a file that can never be saved must not keep the window from closing.
        if (!allowed && !_closeHeldBack)
        {
            _closeHeldBack = true;

            // A restart that was asked for is off, and so are the removals waiting for it.
            viewModel.CancelRestart();
            return;
        }

        viewModel.SaveSession(Placement);

        // Plugins are told last, so what they hear is what happened. They are waited for, but only briefly.
        await viewModel.AnnounceClosingAsync();

        // Closing for a restart: the new copy waits for this one, so it starts only now that the close is going ahead.
        viewModel.StartRestartIfRequested();

        _closeApproved = true;
        Close();
    }
}
