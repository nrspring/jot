using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.App.Sections.Project;

namespace Jot.App.Sections.Home;

public partial class HomeView : UserControl
{
    private INotifyPropertyChanged? _subscribed;

    /// <summary>How far down the page was when it was last left.</summary>
    private Vector _leftAt;

    public HomeView()
    {
        InitializeComponent();

        // Before the box and the list use these keys for themselves.
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        ResultList.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        ResultList.AddHandler(PointerReleasedEvent, OnResultClicked, RoutingStrategies.Bubble, handledEventsToo: true);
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

        // Posted to follow the focusing, which scrolls up to the search box.
        Dispatcher.UIThread.Post(ReturnToPlace, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _leftAt = PageScroll.Offset;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Coming back to a tab of results, as after opening one of them: they are where they were left, with the one opened
    /// selected. Off screen the list can lose both.
    /// </summary>
    private void ReturnToPlace()
    {
        if (DataContext is not HomeViewModel { IsSearching: true, Results.Count: > 0 } vm)
            return;

        var opened = vm.LastOpened is { } row ? vm.Results.IndexOf(row) : -1;
        if (opened >= 0)
            vm.SelectedResult = opened;
        else if (vm.SelectedResult < 0)
            vm.SelectedResult = 0;

        UpdateLayout();
        PageScroll.Offset = _leftAt;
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
            FocusAndSelect(ReviewDialog.NameBox);
        else if (vm.IsNewProjectVisible)
            FocusAndSelect(NewProjectBox);
        else
            FocusAndSelect(SearchBox);
    }

    /// <summary>The arrows move through the results, Enter opens one and Esc clears the search.</summary>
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
                _ = vm.OpenResultAsync(vm.Results[vm.SelectedResult]);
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

    private static ListBoxItem? ResultAt(object? source) => (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);

    /// <summary>A click, with the left or the middle button, opens a result.</summary>
    private void OnResultClicked(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is not (MouseButton.Left or MouseButton.Middle)
            || ResultAt(e.Source) is not { IsPointerOver: true, DataContext: SearchRow row }
            || DataContext is not HomeViewModel vm)
            return;

        e.Handled = true;
        _ = vm.OpenResultAsync(row);
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!ProjectTabsView.IsActivePane(this))
                return;

            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
