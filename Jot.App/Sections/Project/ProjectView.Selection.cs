using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ColorTextBlock.Avalonia;

namespace Jot.App.Sections.Project;

/// <summary>
/// Selecting text in a formatted note. The viewer's own selection only starts when the mouse goes down on a word, and has
/// no word or paragraph selection, so it is switched off and done here over the viewer's blocks of text (paragraphs,
/// headings, list items, code): drag from anywhere, double-click a word, triple-click a paragraph, Ctrl+A for all of it.
/// </summary>
public partial class ProjectView
{
    /// <summary>Where the mouse went down: which block of text and how many characters in. Null when no drag is under way.</summary>
    private (int Block, int Index)? _selectionAnchor;

    private void SetUpNoteSelection()
    {
        // On the space around the viewer, so a drag can start in the margin beside the text.
        var around = DocumentArea;
        around.AddHandler(PointerPressedEvent, OnNotePointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        around.AddHandler(PointerMovedEvent, OnNotePointerMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        around.AddHandler(PointerReleasedEvent, (_, _) => _selectionAnchor = null, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnNoteKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Code is a plain block of text: it is selected whole, or not at all.</summary>
    private static bool IsCode(Control x) => x is TextBlock and not SelectableTextBlock && x.Classes.Contains("CodeBlock");

    private static bool IsListMarker(Control x) => x is CTextBlock && x.Classes.Contains("ListMarker");

    /// <summary>The blocks of text in the open note, in the order they are read.</summary>
    private List<Control> TextBlocks() => NoteViewer.GetVisualDescendants()
        .OfType<Control>()
        .Where(x => (x is CTextBlock or SelectableTextBlock || IsEditorInNote(x) || IsCode(x)) && x.IsEffectivelyVisible
            // One of these is one block, selected whole as code is: its boxes aren't blocks of their own.
            && !IsInEditorInNote(x.GetVisualParent()))
        .ToList();

    /// <summary>A checklist, or a table being edited, where it stands in the note.</summary>
    private static bool IsEditorInNote(Visual x) => x is ChecklistEditorView or TableEditorView;

    private static bool IsInEditorInNote(Visual? x) => x?.GetSelfAndVisualAncestors().Any(IsEditorInNote) == true;

    // What is selected in each block, by position in its text. The renderer's own idea of the selected text loses line
    // breaks, and sometimes whole stretches of a paragraph that has styles inside styles.
    private readonly Dictionary<CTextBlock, (int Start, int End)> _selectedRanges = [];

    private static string TextOf(Control block) => block switch
    {
        CTextBlock c => c.Text ?? string.Empty,
        SelectableTextBlock s => s.Text ?? string.Empty,
        TextBlock t => t.Text ?? string.Empty,
        ChecklistEditorView l => l.AsText,
        TableEditorView t => t.AsText,
        _ => string.Empty
    };

    /// <summary>Part of a block's text, leaving out the words the renderer puts where a picture is.</summary>
    private static string WordsOf(Control block, int start, int end)
    {
        const string picture = "$$Image$$";
        var text = TextOf(block);
        if (block is not CTextBlock c || !HasPicture(c.Content))
            return text[start..end];

        var words = new System.Text.StringBuilder();
        var next = text.IndexOf(picture, StringComparison.Ordinal);
        for (var i = 0; i < end; i++)
        {
            if (i == next)
            {
                i += picture.Length - 1;
                next = text.IndexOf(picture, i + 1, StringComparison.Ordinal);
            }
            else if (i >= start)
            {
                words.Append(text[i]);
            }
        }

        return words.ToString();
    }

    private static bool HasPicture(IEnumerable<CInline> inlines) =>
        inlines.Any(x => x is CImage || (x is CSpan span && HasPicture(span.Content)));

    /// <summary>The block nearest the point, and the character in it nearest the point. Blank space counts: it picks the closest text.</summary>
    private (int Block, int Index)? PositionAt(Point point, List<Control> blocks)
    {
        var best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < blocks.Count; i++)
        {
            if (blocks[i].TranslatePoint(default, NoteViewer) is not { } topLeft || blocks[i].Bounds.Height <= 0)
                continue;

            var width = blocks[i].Bounds.Width;
            var height = blocks[i].Bounds.Height;
            var dy = point.Y < topLeft.Y ? topLeft.Y - point.Y : point.Y > topLeft.Y + height ? point.Y - topLeft.Y - height : 0;
            var dx = point.X < topLeft.X ? topLeft.X - point.X : point.X > topLeft.X + width ? point.X - topLeft.X - width : 0;
            var score = dy * 10000 + dx;
            if (score < bestScore)
            {
                best = i;
                bestScore = score;
            }
        }

        if (best < 0)
            return null;

        var block = blocks[best];
        var local = NoteViewer.TranslatePoint(point, block) ?? default;
        var x = Math.Clamp(local.X, 0, Math.Max(0, block.Bounds.Width - 1));
        var y = Math.Clamp(local.Y, 0, Math.Max(0, block.Bounds.Height - 1));
        var length = TextOf(block).Length;

        // Above the block is its start, below it is its end, whatever x is.
        if (local.Y < 0)
            return (best, 0);

        if (local.Y > block.Bounds.Height)
            return (best, length);

        switch (block)
        {
            case CTextBlock c when c.CalcuatePointerFrom(x, y) is PhysicalTextPointer p:
                return (best, Math.Clamp(p.Index, 0, length));

            case SelectableTextBlock s:
                return (best, Math.Clamp(s.TextLayout.HitTestPoint(new Point(x, y)).TextPosition, 0, length));

            default:
                return (best, local.X < block.Bounds.Width / 2 ? 0 : length);
        }
    }

    /// <summary>Selects from one position to another, in either order, and clears everything else.</summary>
    private void SelectBetween((int Block, int Index) from, (int Block, int Index) to, List<Control> blocks)
    {
        var (first, last) = from.Block < to.Block || (from.Block == to.Block && from.Index <= to.Index) ? (from, to) : (to, from);
        _selectedRanges.Clear();
        for (var i = 0; i < blocks.Count; i++)
        {
            var length = TextOf(blocks[i]).Length;
            var start = i == first.Block ? first.Index : 0;
            var end = i == last.Block ? last.Index : length;
            var inside = i >= first.Block && i <= last.Block && end > start;

            switch (blocks[i])
            {
                case CTextBlock c:
                    if (inside)
                    {
                        c.Select(start == 0 ? c.GetBegin() : c.CalcuatePointerFrom(start), end >= length ? c.GetEnd() : c.CalcuatePointerFrom(end));
                        _selectedRanges[c] = (start, Math.Min(end, length));
                    }
                    else
                    {
                        c.ClearSelection();
                    }

                    c.InvalidateVisual();
                    break;

                case SelectableTextBlock s:
                    if (inside)
                    {
                        s.SelectionStart = start;
                        s.SelectionEnd = end;
                    }
                    else
                    {
                        s.ClearSelection();
                    }

                    break;

                case var editor when IsEditorInNote(editor):
                    editor.Classes.Set("selected", i >= first.Block && i <= last.Block && (i != first.Block || first.Index < length) && (i != last.Block || last.Index > 0));
                    break;

                case TextBlock code when IsCode(code):
                    // Selected whole when the selection reaches into it from either side.
                    MarkCode(code, i >= first.Block && i <= last.Block && (i != first.Block || first.Index < length) && (i != last.Block || last.Index > 0));
                    break;
            }
        }
    }

    private static void MarkCode(TextBlock code, bool selected)
    {
        if (code.FindAncestorOfType<Border>() is { } frame)
            frame.Classes.Set("selected", selected);
    }

    private static bool IsCodeSelected(Control code) => code.FindAncestorOfType<Border>()?.Classes.Contains("selected") == true;

    private void ClearNoteSelection()
    {
        _selectedRanges.Clear();
        foreach (var block in TextBlocks())
        {
            if (block is CTextBlock c)
                c.ClearSelection();
            else if (block is SelectableTextBlock s)
                s.ClearSelection();
            else if (block is TextBlock code && IsCode(code))
                MarkCode(code, false);
            else if (IsEditorInNote(block))
                block.Classes.Set("selected", false);
        }
    }

    private void OnNotePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!NoteViewer.IsVisible || !e.GetCurrentPoint(NoteViewer).Properties.IsLeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<Avalonia.Controls.Primitives.ScrollBar>(includeSelf: true) is not null
            // Nor is one in a checklist or an open table, which have their own.
            || IsInEditorInNote(e.Source as Visual)
            // A click on a code block's copy button isn't the start of a selection.
            || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        var blocks = TextBlocks();
        if (PositionAt(e.GetPosition(NoteViewer), blocks) is not { } at)
            return;

        switch (e.ClickCount)
        {
            case 2:
                // The word the mouse is on.
                var text = TextOf(blocks[at.Block]);
                var start = Math.Min(at.Index, text.Length);
                var end = start;
                while (start > 0 && IsWordCharacter(text[start - 1]))
                    start--;

                while (end < text.Length && IsWordCharacter(text[end]))
                    end++;

                _selectionAnchor = null;
                SelectBetween((at.Block, start), (at.Block, end), blocks);
                break;

            case >= 3:
                // The whole paragraph.
                _selectionAnchor = null;
                SelectBetween((at.Block, 0), (at.Block, TextOf(blocks[at.Block]).Length), blocks);
                break;

            default:
                ClearNoteSelection();
                _selectionAnchor = at;
                break;
        }
    }

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '’';

    private void OnNotePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_selectionAnchor is not { } anchor || !e.GetCurrentPoint(NoteViewer).Properties.IsLeftButtonPressed)
        {
            _selectionAnchor = null;
            return;
        }

        var blocks = TextBlocks();
        if (PositionAt(e.GetPosition(NoteViewer), blocks) is { } at && anchor.Block < blocks.Count)
            SelectBetween(anchor, at, blocks);
    }

    /// <summary>The text selected in the note, one block to a line.</summary>
    private string SelectedNoteText()
    {
        var lines = new List<string>();
        var marker = string.Empty;
        foreach (var block in TextBlocks())
        {
            var text = block switch
            {
                CTextBlock c => _selectedRanges.TryGetValue(c, out var range) ? WordsOf(c, range.Start, range.End) : string.Empty,
                SelectableTextBlock s => s.SelectedText,
                TextBlock t when IsCode(t) => IsCodeSelected(t) ? t.Text : string.Empty,
                _ when IsEditorInNote(block) => block.Classes.Contains("selected") ? TextOf(block) : string.Empty,
                _ => string.Empty
            };

            if (string.IsNullOrEmpty(text))
            {
                marker = string.Empty;
                continue;
            }

            // A list's bullet or number is a block of its own: it goes in front of its item on the same line.
            if (IsListMarker(block))
            {
                marker = text + " ";
                continue;
            }

            lines.Add(marker + text);
            marker = string.Empty;
        }

        return string.Join(Environment.NewLine, lines).Replace(NoteMarkdown.Spacer, string.Empty).ReplaceLineEndings();
    }

    private void SelectAllInNote()
    {
        var blocks = TextBlocks();
        if (blocks.Count > 0)
            SelectBetween((0, 0), (blocks.Count - 1, TextOf(blocks[^1]).Length), blocks);
    }

    private async Task CopyNoteSelectionAsync()
    {
        var text = SelectedNoteText();
        if (text.Length > 0 && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    /// <summary>Ctrl+C copies what is selected in the formatted note, and Ctrl+A selects all of it, when nothing that takes text is being typed in.</summary>
    private void OnNoteKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control || e.Key is not (Key.C or Key.A)
            || _viewModel is not { IsRenderedView: true }
            || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
            return;

        if (e.Key == Key.A)
        {
            SelectAllInNote();
            e.Handled = true;
        }
        else if (SelectedNoteText().Length > 0)
        {
            _ = CopyNoteSelectionAsync();
            e.Handled = true;
        }
    }
}
