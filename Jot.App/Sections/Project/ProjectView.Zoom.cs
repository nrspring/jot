using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Jot.App.Sections.Project;

/// <summary>Ctrl and the mouse wheel make a document's text bigger or smaller, formatted or being edited; Ctrl+0 puts it back.</summary>
public partial class ProjectView
{
    private const double EditorFontSize = 13;

    /// <summary>How much one notch of the wheel changes the size.</summary>
    private const double ZoomStep = 1.1;

    private void SetUpZoom()
    {
        // Heard before the scrolling it would otherwise do.
        DocumentArea.AddHandler(PointerWheelChangedEvent, OnZoomWheel, RoutingStrategies.Tunnel);
    }

    private void StartZooming()
    {
        // Heard by the window: with only the formatted note showing, nothing in this view need have the keyboard.
        TopLevel.GetTopLevel(this)?.AddHandler(KeyDownEvent, OnZoomKeyDown, RoutingStrategies.Tunnel);

        // The size may have been changed in another tab while this one was away.
        NoteZoom.Changed += ApplyZoom;
        ApplyZoom();
    }

    private void StopZooming()
    {
        TopLevel.GetTopLevel(this)?.RemoveHandler(KeyDownEvent, OnZoomKeyDown);
        NoteZoom.Changed -= ApplyZoom;
    }

    /// <summary>Pictures, PDFs and web pages are not text, so they are left alone.</summary>
    private bool CanZoom => _viewModel is { } vm && (vm.IsRenderedView || vm.IsPlainView || vm.IsEditorVisible);

    private void OnZoomWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || e.Delta.Y == 0 || !CanZoom)
            return;

        // A touchpad sends many small parts of a notch, so each counts for its share.
        NoteZoom.Level *= Math.Pow(ZoomStep, e.Delta.Y);
        e.Handled = true;
    }

    private void OnZoomKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.D0 or Key.NumPad0) || e.KeyModifiers is not (KeyModifiers.Control or KeyModifiers.Meta) || !IsEffectivelyVisible || !CanZoom)
            return;

        NoteZoom.Level = 1;
        e.Handled = true;
    }

    private void ApplyZoom()
    {
        var zoom = NoteZoom.Level;
        var scale = zoom == 1 ? null : new ScaleTransform(zoom, zoom);

        // The text wraps differently at the new size, so what was being read is looked up before and put back after.
        var restoreNote = HoldNotePlace();
        var restorePlain = HoldPlainPlace();
        NoteZoomHost.LayoutTransform = scale;
        PlainZoomHost.LayoutTransform = scale;
        restoreNote?.Invoke();
        restorePlain?.Invoke();

        SetEditorFontSize(EditorFontSize * zoom);
    }

    /// <summary>What puts the formatted note back where it is now, or null when it is at the top or not showing.</summary>
    private Action? HoldNotePlace()
    {
        if (!NoteViewer.IsEffectivelyVisible || NoteViewer.ScrollValue.Y <= 0)
            return null;

        // The first block of text still showing, and where its top is: above the view's (a share of its height) or below.
        foreach (var block in TextBlocks())
        {
            if (block.TranslatePoint(default, NoteViewer) is not { } at || at.Y + block.Bounds.Height <= 0 || block.Bounds.Height <= 0)
                continue;

            var share = at.Y / block.Bounds.Height;
            return () =>
            {
                UpdateLayout();
                if (block.TranslatePoint(default, NoteViewer) is not { } now)
                    return;

                var wanted = at.Y < 0 ? share * block.Bounds.Height : at.Y;
                NoteViewer.ScrollValue = new Vector(NoteViewer.ScrollValue.X, NoteViewer.ScrollValue.Y + now.Y - wanted);
            };
        }

        return null;
    }

    /// <summary>The same for a file shown as it is. It is one block of text, so how far through it is what is kept.</summary>
    private Action? HoldPlainPlace()
    {
        if (!PlainScroller.IsEffectivelyVisible || PlainScroller.Offset.Y <= 0 || PlainScroller.Extent.Height <= 0)
            return null;

        var share = PlainScroller.Offset.Y / PlainScroller.Extent.Height;
        return () =>
        {
            UpdateLayout();
            PlainScroller.Offset = new Vector(PlainScroller.Offset.X, share * PlainScroller.Extent.Height);
        };
    }

    /// <summary>The editor's text is set at the new size rather than stretched. The line at the top stays at the top.</summary>
    private void SetEditorFontSize(double size)
    {
        if (EditorBox.FontSize == size)
            return;

        var view = EditorBox.TextArea.TextView;

        // A pixel in, so that a line starting exactly at the top isn't taken for the one above it.
        int? top = EditorBox.IsEffectivelyVisible && view.VisualLinesValid
            ? view.GetDocumentLineByVisualTop(view.VerticalOffset + 1).LineNumber
            : null;

        EditorBox.FontSize = size;

        // Scrolled through its scroll viewer: the editor's own ScrollToVerticalOffset does nothing.
        if (top is { } line && EditorBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroller)
        {
            EditorBox.UpdateLayout();
            scroller.Offset = new Vector(scroller.Offset.X, view.GetVisualTopByDocumentLine(line));
        }
    }
}
