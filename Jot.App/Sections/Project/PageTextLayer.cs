using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;

namespace Jot.App.Sections.Project;

/// <summary>
/// Lies over a drawn PDF page and lets its text be selected: drag, Shift-click to extend, double-click a word,
/// triple-click a line, Ctrl+A for the page and Ctrl+C to copy. Over a picture there is no text, and it does nothing.
/// </summary>
public sealed class PageTextLayer : Control
{
    public static readonly StyledProperty<MediaPage?> PageProperty = AvaloniaProperty.Register<PageTextLayer, MediaPage?>(nameof(Page));

    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);

    private int _anchor;
    private int _start;
    private int _end;
    private bool _dragging;

    public PageTextLayer()
    {
        Focusable = true;
        FocusAdorner = null;
    }

    public MediaPage? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    public string SelectedText => Page?.Text?.Between(_start, _end) ?? string.Empty;

    public void SelectAll() => Select(0, Page?.Text?.Length ?? 0);

    public void ClearSelection() => Select(0, 0);

    private void Select(int start, int end)
    {
        (_start, _end) = start <= end ? (start, end) : (end, start);
        InvalidateVisual();
    }

    public async Task CopyAsync()
    {
        var text = SelectedText;
        if (text.Length > 0 && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    /// <summary>How many bitmap pixels there are to one of the layer's, which is as big as the page is shown.</summary>
    private double Scale => Page is { } page && Bounds.Width > 0 ? page.Image.PixelSize.Width / Bounds.Width : 1;

    public override void Render(DrawingContext context)
    {
        // Filled with nothing, so that the pointer is heard all over the page and not only where it is shaded.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Page?.Text is not { } text || _end <= _start || !this.TryFindResource("HighlightBrush", out var found) || found is not IBrush brush)
            return;

        var scale = Scale;
        foreach (var box in text.Highlights(_start, _end))
            context.FillRectangle(brush, new Rect(box.X / scale, box.Y / scale, box.Width / scale, box.Height / scale));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Page?.Text is not { } text || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        Focus();
        var at = e.GetPosition(this) * Scale;
        if (e.ClickCount == 2)
        {
            var (start, end) = text.WordAt(at);
            Select(start, end);
        }
        else if (e.ClickCount >= 3)
        {
            var (start, end) = text.LineAt(at);
            Select(start, end);
        }
        else
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift) || _end <= _start)
                _anchor = text.PositionAt(at);

            Select(_anchor, text.PositionAt(at));
            _dragging = true;
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Page?.Text is not { } text)
        {
            Cursor = null;
            return;
        }

        var point = e.GetPosition(this);
        if (!_dragging)
        {
            Cursor = text.IsOverText(point * Scale) ? TextCursor : null;
            return;
        }

        Select(_anchor, text.PositionAt(point * Scale));
        // Dragging past the edge of the panel scrolls the page along.
        this.BringIntoView(new Rect(point, new Size(1, 1)));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging)
            return;

        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Page?.Text is null || e.KeyModifiers is not (KeyModifiers.Control or KeyModifiers.Meta))
            return;

        if (e.Key == Key.A)
            SelectAll();
        else if (e.Key == Key.C && SelectedText.Length > 0)
            _ = CopyAsync();
        else
            return;

        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty)
            ClearSelection();
    }
}
