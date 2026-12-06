using Avalonia.Controls;
using Avalonia.Input;

namespace Jot.App.Sections.PluginApproval;

public partial class PluginApprovalWindow : Window
{
    public PluginApprovalWindow() => InitializeComponent();

    public PluginApprovalWindow(PluginApprovalViewModel viewModel) : this()
    {
        DataContext = viewModel;
        viewModel.Finished += (_, _) => Close();
    }

    /// <summary>
    /// Shows the popup over <paramref name="owner"/> and waits for the decision. Closing the window, Escape and the
    /// title bar's close button decline everything.
    /// </summary>
    public static async Task<PluginApprovalResult> AskAsync(PluginApprovalViewModel viewModel, Window? owner)
    {
        var window = new PluginApprovalWindow(viewModel);

        // At start-up the main window may not be on screen yet, and a dialog needs an owner that is.
        if (owner is { IsVisible: false })
        {
            var shown = new TaskCompletionSource();
            void Done(object? s, EventArgs e) => shown.TrySetResult();
            owner.Opened += Done;
            owner.Closed += Done;
            if (!owner.IsVisible)
                await shown.Task;
            owner.Opened -= Done;
            owner.Closed -= Done;
            if (!owner.IsVisible)
                owner = null;
        }

        if (owner is not null)
            await window.ShowDialog(owner);
        else
        {
            var closed = new TaskCompletionSource();
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show();
            await closed.Task;
        }

        viewModel.Decline(); // Does nothing if a decision was made.
        return viewModel.Result!;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        // Folders being removed are not left half done by a close in the middle.
        if (DataContext is PluginApprovalViewModel { IsBusy: true })
        {
            e.Cancel = true;
            return;
        }

        (DataContext as PluginApprovalViewModel)?.Decline();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Escape && !e.Handled)
        {
            e.Handled = true;
            Close();
        }
    }
}
