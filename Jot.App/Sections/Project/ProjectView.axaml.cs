using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Jot.App.Sections.Project;

public partial class ProjectView : UserControl
{
    private INotifyPropertyChanged? _subscribed;

    public ProjectView()
    {
        InitializeComponent();
        RenameBox.LostFocus += (_, _) =>
        {
            if (DataContext is ProjectViewModel vm)
                vm.EndRename();
        };
        // Clicking blank space doesn't take focus from the box, so a click anywhere else also ends the rename.
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (DataContext is ProjectViewModel { IsRenaming: true } vm && !RenameBox.IsPointerOver)
                vm.EndRename();
        }, RoutingStrategies.Tunnel);
    }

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

    // The page is initialized before it is shown, so the rename dialog can already be open by the time the view
    // is attached and bound. Look again then, as well as whenever a dialog opens later.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FocusOpenDialog();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProjectViewModel.IsNewItemVisible) or nameof(ProjectViewModel.IsReviewVisible)
            or nameof(ProjectViewModel.ReviewFolderName))
            FocusOpenDialog();

        else if (e.PropertyName == nameof(ProjectViewModel.IsRenaming) && DataContext is ProjectViewModel { IsRenaming: true })
            FocusAndSelect(RenameBox);
    }

    /// <summary>Puts the cursor in the name box of whichever dialog is open, so the user can type straight away.</summary>
    private void FocusOpenDialog()
    {
        if (DataContext is not ProjectViewModel vm)
            return;

        if (vm.IsReviewVisible)
            FocusAndSelect(ReviewBox);
        else if (vm.IsNewItemVisible)
            FocusAndSelect(NewItemBox);
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private static void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
