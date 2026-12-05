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

        if (_closeApproved || e.Cancel || DataContext is not MainWindowViewModel { CurrentViewModel: { } page })
            return;

        // The question is asked asynchronously, so hold the window open until it is answered.
        e.Cancel = true;
        _ = CloseWhenPageAllowsAsync(page);
    }

    private async Task CloseWhenPageAllowsAsync(NRS.Mvvm.ViewModels.PageViewModel page)
    {
        var allowed = await page.CanNavigateAwayAsync();

        // If the page couldn't save, stay open once so the reason on the page is seen. Closing again leaves anyway:
        // a file that can never be saved must not keep the window from closing.
        if (!allowed && !_closeHeldBack)
        {
            _closeHeldBack = true;
            return;
        }

        _closeApproved = true;
        Close();
    }
}
