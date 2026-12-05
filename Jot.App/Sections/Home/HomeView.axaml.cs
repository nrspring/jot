using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Jot.App.Sections.Home;

public partial class HomeView : UserControl
{
    private INotifyPropertyChanged? _subscribed;

    public HomeView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribed is not null)
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;

        _subscribed = DataContext as INotifyPropertyChanged;
        if (_subscribed is not null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;

        FocusOpenDialog();
    }

    // The page is initialized before it is shown, so a dialog can already be open by the time the view is
    // attached and bound. Look again then, as well as whenever a dialog opens later.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FocusOpenDialog();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HomeViewModel.IsNewProjectVisible) or nameof(HomeViewModel.IsReviewVisible))
            FocusOpenDialog();
    }

    /// <summary>Puts the cursor in the name box of whichever dialog is open, so the user can type straight away.</summary>
    private void FocusOpenDialog()
    {
        if (DataContext is not HomeViewModel vm)
            return;

        if (vm.IsReviewVisible)
            FocusAndSelect(ReviewBox);
        else if (vm.IsNewProjectVisible)
            FocusAndSelect(NewProjectBox);
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private static void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
