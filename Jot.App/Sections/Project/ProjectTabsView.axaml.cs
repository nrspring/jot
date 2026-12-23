using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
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
    }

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

    // ----- Dragging a tab to another place in the strip -----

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

            // Picking a tab up shows it, as pressing it would have.
            tabs.Select(tab);
        }

        MoveUnder(tabs, tab, e.GetPosition(Strip.ItemsPanelRoot));
    }

    private void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
            EndDrag();
    }

    private void EndDrag()
    {
        if (_pressed is not null)
            _pressed.IsDragging = false;

        _pressed = null;
        _dragging = false;
    }

    /// <summary>
    /// Moves the dragged tab to where the pointer is, as the tabs are laid out now. A tab that is wider than the one it is
    /// passing is only swapped once the pointer is past the point where the two would not just swap straight back.
    /// </summary>
    private void MoveUnder(ProjectTabsViewModel tabs, ProjectTab dragged, Point at)
    {
        var from = tabs.Tabs.IndexOf(dragged);
        if (from < 0 || Strip.ContainerFromIndex(from) is not { } mine)
            return;

        for (var i = 0; i < tabs.Tabs.Count; i++)
        {
            if (i == from || Strip.ContainerFromIndex(i) is not { } other || !other.Bounds.Contains(at))
                continue;

            // On the same row the pointer must be well into the tab it is passing. On another row (the strip wraps) any part will do.
            if (Math.Abs(other.Bounds.Top - mine.Bounds.Top) < 1)
            {
                if (i > from && at.X < other.Bounds.Right - mine.Bounds.Width)
                    return;

                if (i < from && at.X > other.Bounds.Left + mine.Bounds.Width)
                    return;
            }

            tabs.Move(dragged, i);

            // The tabs are measured again now, so the next move is worked out from where they are, not where they were.
            Strip.UpdateLayout();
            return;
        }
    }

    // ----- Right-clicking a tab -----

    private void OnStripContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not ProjectTabsViewModel tabs || TabAt(e.Source) is not { } tab)
            return;

        var menu = new ContextMenu();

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
