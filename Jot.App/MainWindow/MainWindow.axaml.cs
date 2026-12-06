using Avalonia.Controls;

namespace Jot.App.MainWindow;

public partial class MainWindow : Window
{
    /// <summary>True once the open page has been asked, so closing can go ahead.</summary>
    private bool _closeApproved;

    /// <summary>True after a close was held back because the page couldn't save. A second close goes ahead anyway.</summary>
    private bool _closeHeldBack;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Jot - {VersionInfo.VERSION}";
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

        // Plugins are told last, so what they hear is what happened. They are waited for, but only briefly.
        await viewModel.AnnounceClosingAsync();

        // Closing for a restart: the new copy waits for this one, so it starts only now that the close is going ahead.
        viewModel.StartRestartIfRequested();

        _closeApproved = true;
        Close();
    }
}
