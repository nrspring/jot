using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Jot.App.Support.Styles;

namespace Jot.App.Sections.Project;

/// <summary>The view of pictures and PDF pages: one selection at a time, and the menu a right click brings up.</summary>
public partial class ProjectView
{
    private void SetUpPageSelection()
    {
        MediaView.ContextRequested += OnMediaContextRequested;
        // A click anywhere in the view lets go of what was selected on the other pages.
        MediaView.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(MediaView).Properties.IsLeftButtonPressed
                || (e.Source as Visual)?.FindAncestorOfType<Avalonia.Controls.Primitives.ScrollBar>(includeSelf: true) is not null)
                return;

            foreach (var layer in MediaView.GetVisualDescendants().OfType<PageTextLayer>().Where(x => x != e.Source))
                layer.ClearSelection();
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Right-clicking an open picture, or a page of a PDF, offers to copy it. On a page with text, copying the selected
    /// words comes first.
    /// </summary>
    private void OnMediaContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not PageTextLayer { Page: { } page } layer)
            return;

        var menu = new ContextMenu();
        if (page.Text is not null)
        {
            var copy = new MenuItem { Header = "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control), IsEnabled = layer.SelectedText.Length > 0 }
                .WithIcon(JotIcons.Copy);
            copy.Click += async (_, _) => await layer.CopyAsync();

            var all = new MenuItem { Header = "Select all on page", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) }.WithIcon(JotIcons.SelectAll);
            all.Click += (_, _) =>
            {
                layer.Focus();
                layer.SelectAll();
            };

            menu.Items.Add(copy);
            menu.Items.Add(all);
            if (SearchItem(layer.SelectedText) is { } search)
                menu.Items.Add(search);

            menu.Items.Add(new Separator());
        }

        var isPdf = _viewModel?.DocumentPath?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true;
        menu.Items.Add(CopyImageItem(page.Image, isPdf ? "Copy page as image" : "Copy image"));
        menu.Open(MediaView);
        e.Handled = true;
    }
}
