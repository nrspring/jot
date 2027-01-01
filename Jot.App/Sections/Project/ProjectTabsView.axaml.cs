using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.App.Sections.Home;
using Jot.App.Support.Styles;

namespace Jot.App.Sections.Project;

public partial class ProjectTabsView : UserControl
{
    /// <summary>How far, in pixels, the pointer has to go with the button down before a press on a tab becomes a drag. Less is a click.</summary>
    private const double DragDistance = 6;

    /// <summary>The tab the left button went down on, until it comes up.</summary>
    private ProjectTab? _pressed;

    private Point _pressedAt;

    /// <summary>True once the pointer has gone far enough with the button down for the tab to be moving.</summary>
    private bool _dragging;

    private enum DropPosition { Before, Split, After }

    private (Border Border, string Class)? _dropPreview;

    private ProjectTabsViewModel? _tabs;

    public ProjectTabsView()
    {
        InitializeComponent();
        Strip.AddHandler(PointerReleasedEvent, OnStripPointerReleased, RoutingStrategies.Tunnel);

        // The tabs hold buttons, which take the press, so the drag is watched from above them. Once it is a drag the strip
        // takes the pointer, which is also what stops the button under it from counting the release as a click.
        Strip.AddHandler(PointerPressedEvent, OnStripPointerPressed, RoutingStrategies.Tunnel);
        Strip.AddHandler(PointerMovedEvent, OnStripPointerMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        Strip.AddHandler(PointerReleasedEvent, OnDragPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        Strip.PointerCaptureLost += (_, _) => EndDrag();
        Strip.ContextRequested += OnStripContextRequested;
        PaneGrid.AddHandler(PointerPressedEvent, (_, e) => ActivatePane(e.Source), RoutingStrategies.Tunnel);
        PaneGrid.AddHandler(GotFocusEvent, (_, e) =>
        {
            // Closing a menu can restore focus to the previous pane after a tab command has selected a new one.
            if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
                ActivatePane(e.Source);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_tabs is not null)
            _tabs.PropertyChanged -= OnTabsChanged;

        _tabs = DataContext as ProjectTabsViewModel;
        if (_tabs is not null)
            _tabs.PropertyChanged += OnTabsChanged;

        RenderPanes();
    }

    private void OnTabsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProjectTabsViewModel.Panes))
            RenderPanes();
        else if (e.PropertyName == nameof(ProjectTabsViewModel.Selected) && _tabs?.Selected is { } tab)
            Dispatcher.UIThread.Post(() => FocusPane(tab), DispatcherPriority.Background);
    }

    /// <summary>Keep visible views in place when focus changes or a pane expands to fill the window.</summary>
    private void RenderPanes()
    {
        var (left, right) = _tabs?.Panes ?? default;
        foreach (var view in PaneGrid.Children.Where(x => x != PaneDivider && x != left?.View && x != right?.View).ToList())
            PaneGrid.Children.Remove(view);

        var split = right is not null;
        var wasSplit = PaneDivider.IsVisible;
        PaneDivider.IsVisible = split;
        PaneGrid.ColumnDefinitions[0].MinWidth = split ? 340 : 0;
        PaneGrid.ColumnDefinitions[2].MinWidth = split ? 340 : 0;
        ShowPane(left, 0, split ? 1 : 3, split);
        ShowPane(right, 2, 1, split);

        if (wasSplit && !split && _tabs?.Selected is { } tab)
            Dispatcher.UIThread.Post(() => FocusPane(tab), DispatcherPriority.Background);
    }

    private void ShowPane(ProjectTab? tab, int column, int span, bool split)
    {
        if (tab?.View is not { } view)
            return;

        Grid.SetColumn(view, column);
        Grid.SetColumnSpan(view, span);
        view.ClipToBounds = true;
        view.Focusable = true;
        view.IsTabStop = false;
        if (view is ProjectView project)
            project.SetSplitLayout(split);
        else
            view.Classes.Set("split", split);

        if (!PaneGrid.Children.Contains(view))
            PaneGrid.Children.Add(view);
    }

    private void ActivatePane(object? source)
    {
        if (_tabs is not { IsSplit: true } tabs || source is not Visual visual)
            return;

        var (left, right) = tabs.Panes;
        var tab = IsInPane(right, visual) ? right : IsInPane(left, visual) ? left : null;
        if (tab is not null)
            tabs.Select(tab);
    }

    private static bool IsInPane(ProjectTab? tab, Visual? visual) =>
        tab is not null && visual is not null && (tab.View == visual || tab.View.IsVisualAncestorOf(visual));

    private void FocusPane(ProjectTab tab)
    {
        if (_tabs?.Selected != tab || !tab.View.IsEffectivelyVisible
            || IsInPane(tab, TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual))
            return;

        if (tab.Page is HomeViewModel home)
            home.FocusSearch();
        else
            tab.View.Focus();
    }

    internal static bool IsActivePane(Control view) =>
        view.FindAncestorOfType<ProjectTabsView>()?._tabs?.Selected?.View == view;

    /// <summary>The tab whatever was clicked is part of.</summary>
    private static ProjectTab? TabAt(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors()
            .OfType<Control>()
            .Select(x => x.DataContext)
            .OfType<ProjectTab>()
            .FirstOrDefault();

    /// <summary>A middle click on a tab closes it, as in a browser.</summary>
    private void OnStripPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Middle || DataContext is not ProjectTabsViewModel tabs)
            return;

        if (TabAt(e.Source) is not { } tab)
            return;

        e.Handled = true;
        tabs.CloseCommand.Execute(tab);
    }

    // ----- Dragging a tab to reorder it or split the view -----

    private void OnStripPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        EndDrag();
        if (!e.GetCurrentPoint(Strip).Properties.IsLeftButtonPressed)
            return;

        _pressed = TabAt(e.Source);
        _pressedAt = e.GetPosition(Strip);
    }

    private void OnStripPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } tab || DataContext is not ProjectTabsViewModel tabs)
            return;

        // The button came up somewhere this didn't see.
        if (!e.GetCurrentPoint(Strip).Properties.IsLeftButtonPressed)
        {
            EndDrag();
            return;
        }

        if (!_dragging)
        {
            var moved = e.GetPosition(Strip) - _pressedAt;
            if (Math.Abs(moved.X) < DragDistance && Math.Abs(moved.Y) < DragDistance)
                return;

            _dragging = true;
            tab.IsDragging = true;
            e.Pointer.Capture(Strip);
        }

        PreviewDrop(DropTarget(tabs, tab, e));
    }

    private void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left)
            return;

        if (!_dragging || _pressed is not { } dragged || _tabs is not { } tabs)
        {
            EndDrag();
            return;
        }

        var drop = DropTarget(tabs, dragged, e);
        EndDrag();
        e.Handled = true;
        e.Pointer.Capture(null);

        if (drop is not { } target)
            return;

        if (target.Position == DropPosition.Split)
        {
            var wasActive = tabs.Selected == dragged;
            tabs.ShowSideBySide(target.Tab, dragged);
            if (wasActive)
                Dispatcher.UIThread.Post(() => FocusPane(dragged), DispatcherPriority.Background);

            return;
        }

        var from = tabs.Tabs.IndexOf(dragged);
        var insertAt = tabs.Tabs.IndexOf(target.Tab);
        if (target.Position == DropPosition.After)
            insertAt++;
        if (from < insertAt)
            insertAt--;

        tabs.Move(dragged, insertAt);
        tabs.Select(dragged);
    }

    private void EndDrag()
    {
        if (_pressed is not null)
            _pressed.IsDragging = false;

        _pressed = null;
        _dragging = false;
        PreviewDrop(null);
    }

    /// <summary>The middle of a tab opens a split. Its edges insert the dragged tab before or after it.</summary>
    private (ProjectTab Tab, Border Border, DropPosition Position)? DropTarget(ProjectTabsViewModel tabs, ProjectTab dragged, PointerEventArgs e)
    {
        if (Strip.ItemsPanelRoot is not { } panel || !tabs.Tabs.Contains(dragged))
            return null;

        var at = e.GetPosition(panel);
        for (var i = 0; i < tabs.Tabs.Count; i++)
        {
            var tab = tabs.Tabs[i];
            if (tab == dragged || Strip.ContainerFromIndex(i) is not { } container || !container.Bounds.Contains(at))
                continue;

            var border = container.GetVisualDescendants().OfType<Border>().FirstOrDefault(x => x.Classes.Contains("Tab"));
            if (border is null)
                return null;

            var edge = Math.Min(container.Bounds.Width / 4, 20);
            var position = at.X < container.Bounds.Left + edge ? DropPosition.Before
                : at.X >= container.Bounds.Right - edge ? DropPosition.After
                : DropPosition.Split;
            return (tab, border, position);
        }

        return null;
    }

    private void PreviewDrop((ProjectTab Tab, Border Border, DropPosition Position)? drop)
    {
        var cssClass = drop?.Position switch
        {
            DropPosition.Before => "drop-before",
            DropPosition.After => "drop-after",
            _ => "drop-split"
        };
        (Border Border, string Class)? preview = drop is { } target ? (target.Border, cssClass) : null;
        if (preview == _dropPreview)
            return;

        if (_dropPreview is { } previous)
            previous.Border.Classes.Remove(previous.Class);
        if (preview is { } next)
            next.Border.Classes.Add(next.Class);

        _dropPreview = preview;
    }

    // ----- Right-clicking a tab -----

    private void OnStripContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not ProjectTabsViewModel tabs || TabAt(e.Source) is not { } tab)
            return;

        var menu = new ContextMenu();

        if (tabs.CanShowOnRight(tab))
        {
            var split = new MenuItem { Header = "Show side by side" }.WithIcon(JotIcons.Split);
            split.Click += (_, _) => tabs.ShowOnRight(tab);
            menu.Items.Add(split);
            menu.Items.Add(new Separator());
        }

        if (tab.CanClose)
        {
            var close = new MenuItem { Header = "Close" }.WithIcon(JotIcons.Close);
            close.Click += (_, _) => tabs.CloseCommand.Execute(tab);
            menu.Items.Add(close);
        }

        var others = new MenuItem { Header = "Close all other tabs", IsEnabled = tabs.Tabs.Count > 1 };
        others.Click += async (_, _) => await tabs.CloseOthersAsync(tab);
        menu.Items.Add(others);

        var right = new MenuItem { Header = "Close tabs to the right", IsEnabled = tabs.HasTabsToRight(tab) };
        right.Click += async (_, _) => await tabs.CloseToRightAsync(tab);
        menu.Items.Add(right);

        menu.Items.Add(new Separator());

        var all = new MenuItem { Header = "Close all tabs" };
        all.Click += async (_, _) => await tabs.CloseAllTabsAsync();
        menu.Items.Add(all);

        menu.Open(Strip);
        e.Handled = true;
    }
}
