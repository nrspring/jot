using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// In the Markdown editor, shows HTML that a note may not use (<see cref="HtmlInNotes.Disallowed"/>): each such tag is boxed in
/// red, with a small information icon in front of it that says, when pointed at, that it isn't allowed and why. It is only
/// drawn: the text in the editor, and the file, are not changed.
/// </summary>
public sealed class DisallowedHtmlMarks : VisualLineElementGenerator, IBackgroundRenderer
{
    private static readonly Color Red = Color.Parse("#E5484D");
    private static readonly IBrush Fill = new SolidColorBrush(Color.FromArgb(0x38, 0xE5, 0x48, 0x4D)).ToImmutable();
    private static readonly IPen Outline = new Pen(new SolidColorBrush(Red).ToImmutable(), 1).ToImmutable();

    private readonly TextEditor _editor;
    private readonly Func<bool> _isMarkdown;
    private List<HtmlInNotes.DisallowedTag> _tags = [];
    private bool _stale = true;

    private DisallowedHtmlMarks(TextEditor editor, Func<bool> isMarkdown)
    {
        _editor = editor;
        _isMarkdown = isMarkdown;
    }

    /// <summary>Starts marking in <paramref name="editor"/>, for as long as <paramref name="isMarkdown"/> says what is open is a Markdown note.</summary>
    public static void Install(TextEditor editor, Func<bool> isMarkdown)
    {
        var marks = new DisallowedHtmlMarks(editor, isMarkdown);
        var view = editor.TextArea.TextView;
        view.ElementGenerators.Add(marks);
        view.BackgroundRenderers.Add(marks);

        // The text can be swapped for another document as well as edited.
        void Watch() { if (editor.Document is { } document) document.Changing += (_, _) => marks._stale = true; }
        editor.DocumentChanged += (_, _) =>
        {
            marks._stale = true;
            Watch();
        };

        Watch();
    }

    /// <summary>The tags to mark, found again only when the text has changed since they were last found.</summary>
    private List<HtmlInNotes.DisallowedTag> Tags()
    {
        if (!_isMarkdown())
            return [];

        if (_stale)
        {
            _tags = _editor.Document is { } document ? HtmlInNotes.Disallowed(document.Text) : [];
            _stale = false;
        }

        return _tags;
    }

    // ----- The red box. -----

    public KnownLayer Layer => KnownLayer.Selection;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!textView.VisualLinesValid || textView.VisualLines.Count == 0 || Tags() is not { Count: > 0 } tags)
            return;

        var first = textView.VisualLines[0].FirstDocumentLine.Offset;
        var last = textView.VisualLines[^1].LastDocumentLine.EndOffset;
        foreach (var tag in tags)
        {
            if (tag.End < first || tag.Start > last)
                continue;

            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = tag.Start, Length = tag.Length }))
                drawingContext.DrawRectangle(Fill, Outline, rect.Inflate(new Thickness(1, 0)), 3, 3);
        }
    }

    // ----- The icon in front of it. -----

    public override int GetFirstInterestedOffset(int startOffset)
    {
        var tags = Tags();
        var end = CurrentContext.VisualLine.LastDocumentLine.EndOffset;

        // The tags are in order, so the first one at or after the start is the one wanted.
        var low = 0;
        var high = tags.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (tags[middle].Start < startOffset)
                low = middle + 1;
            else
                high = middle;
        }

        return low < tags.Count && tags[low].Start <= end ? tags[low].Start : -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        var tag = Tags().FirstOrDefault(x => x.Start == offset);
        if (tag.Name is null)
            return null;

        var size = Math.Max(10, CurrentContext.GlobalTextRunProperties.FontRenderingEmSize);
        var icon = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Red),
            Margin = new Thickness(0, 0, 3, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Help),
            Child = new TextBlock
            {
                Text = "i",
                Foreground = Brushes.White,
                FontWeight = FontWeight.Bold,
                FontFamily = FontFamily.Default,
                FontSize = size * 0.75,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        ToolTip.SetTip(icon, new TextBlock { Text = tag.Why, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
        ToolTip.SetShowDelay(icon, 150);
        return new InlineObjectElement(0, icon);
    }
}
