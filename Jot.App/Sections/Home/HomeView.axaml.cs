using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.App.Support.Styles;

namespace Jot.App.Sections.Home;

public partial class HomeView : UserControl
{
    private INotifyPropertyChanged? _subscribed;

    public HomeView()
    {
        InitializeComponent();

        // Before the box and the list use these keys for themselves.
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        ResultList.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        ResultList.AddHandler(PointerReleasedEvent, OnResultClicked, RoutingStrategies.Bubble, handledEventsToo: true);
        ResultList.ContextRequested += OnResultContextRequested;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribed is not null)
        {
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
            ((HomeViewModel)_subscribed).SearchFocusRequested -= OnSearchFocusRequested;
        }

        _subscribed = DataContext as HomeViewModel;
        if (_subscribed is HomeViewModel vm)
        {
            vm.PropertyChanged += OnViewModelPropertyChanged;
            vm.SearchFocusRequested += OnSearchFocusRequested;
        }

        FocusWhereTypingGoes();
    }

    // The page is initialized before it is shown, so a dialog can already be open by the time the view is
    // attached and bound. Look again then, as well as whenever a dialog opens later.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FocusWhereTypingGoes();

        // Coming back to the tab: the list drops its selection while it is off screen.
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is HomeViewModel { Results.Count: > 0, SelectedResult: < 0 } vm)
                vm.SelectedResult = 0;
        }, DispatcherPriority.Input);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HomeViewModel.IsNewProjectVisible) or nameof(HomeViewModel.IsReviewVisible))
            FocusWhereTypingGoes();
    }

    private void OnSearchFocusRequested(object? sender, EventArgs e) => FocusWhereTypingGoes();

    /// <summary>
    /// Puts the cursor in the name box of whichever dialog is open, or else in the search box, so the user can type
    /// straight away.
    /// </summary>
    private void FocusWhereTypingGoes()
    {
        if (DataContext is not HomeViewModel vm)
            return;

        if (vm.IsReviewVisible)
            FocusAndSelect(ReviewBox);
        else if (vm.IsNewProjectVisible)
            FocusAndSelect(NewProjectBox);
        else
            FocusAndSelect(SearchBox);
    }

    /// <summary>The arrows move through the results, Enter opens one (in a new tab with Ctrl) and Esc clears the search.</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not HomeViewModel { IsSearching: true } vm)
            return;

        switch (e.Key)
        {
            case Key.Down or Key.Up when vm.Results.Count > 0:
                vm.SelectedResult = Math.Clamp(vm.SelectedResult + (e.Key == Key.Down ? 1 : -1), 0, vm.Results.Count - 1);
                ResultList.ScrollIntoView(vm.SelectedResult);
                break;
            case Key.Enter when vm.SelectedResult >= 0 && vm.SelectedResult < vm.Results.Count:
                _ = vm.OpenResultAsync(vm.Results[vm.SelectedResult], WantsNewTab(e.KeyModifiers));
                break;
            case Key.Escape:
                vm.ClearSearch();
                SearchBox.Focus();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static bool WantsNewTab(KeyModifiers modifiers) => (modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;

    private static ListBoxItem? ResultAt(object? source) => (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);

    /// <summary>A click opens a result. With Ctrl, or the middle button, it opens in a new tab.</summary>
    private void OnResultClicked(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is not (MouseButton.Left or MouseButton.Middle)
            || ResultAt(e.Source) is not { IsPointerOver: true, DataContext: SearchRow row }
            || DataContext is not HomeViewModel vm)
            return;

        e.Handled = true;
        _ = vm.OpenResultAsync(row, e.InitialPressMouseButton == MouseButton.Middle || WantsNewTab(e.KeyModifiers));
    }

    private void OnResultContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ResultAt(e.Source) is not { DataContext: SearchRow row } item || DataContext is not HomeViewModel vm)
            return;

        var open = new MenuItem { Header = "Open" }.WithIcon(row.RelativePath is null ? JotIcons.FolderOpen : JotIcons.File);
        open.Click += (_, _) => _ = vm.OpenResultAsync(row, inNewTab: false);

        var newTab = new MenuItem { Header = "Open in new tab" }.WithIcon(JotIcons.OpenInNew);
        newTab.Click += (_, _) => _ = vm.OpenResultAsync(row, inNewTab: true);

        var menu = new ContextMenu();
        menu.Items.Add(open);
        menu.Items.Add(newTab);
        menu.Open(item);
        e.Handled = true;
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private static void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
