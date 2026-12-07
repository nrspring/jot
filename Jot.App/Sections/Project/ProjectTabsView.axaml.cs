using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Jot.App.Sections.Project;

public partial class ProjectTabsView : UserControl
{
    public ProjectTabsView()
    {
        InitializeComponent();
        Strip.AddHandler(PointerReleasedEvent, OnStripPointerReleased, RoutingStrategies.Tunnel);
    }

    /// <summary>A middle click on a tab closes it, as in a browser.</summary>
    private void OnStripPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Middle || DataContext is not ProjectTabsViewModel tabs)
            return;

        var tab = (e.Source as Visual)?.GetSelfAndVisualAncestors()
            .OfType<Control>()
            .Select(x => x.DataContext)
            .OfType<ProjectTab>()
            .FirstOrDefault();
        if (tab is null)
            return;

        e.Handled = true;
        tabs.CloseCommand.Execute(tab);
    }
}
