using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.Document;

namespace Jot.App.Sections.Project;

/// <summary>
/// Tables in a note being edited: a button that offers a grid to pick a size from and writes out the Markdown for it, and
/// Tab / Shift+Tab to move between the cells of a table (Tab in the last cell adds a row), so it isn't typed out by hand.
/// </summary>
public partial class ProjectView
{
    private const int PickerColumns = 8;
    private const int PickerRows = 8;

    private readonly Border[,] _pickerCells = new Border[PickerRows, PickerColumns];
    private TextBlock? _pickerLabel;
    private Flyout? _tableFlyout;

    private void SetUpTablePicker()
    {
        var faint = this.TryFindResource("FaintTextBrush", ActualThemeVariant, out var f) && f is IBrush fb ? fb : Brushes.Gray;
        _pickerLabel = new TextBlock { Text = "Insert a table", Margin = new Thickness(2, 0, 0, 8), FontSize = 12, Foreground = faint };

        var grid = new Grid { Background = Brushes.Transparent };
        for (var i = 0; i < PickerRows; i++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var i = 0; i < PickerColumns; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        for (var row = 0; row < PickerRows; row++)
        {
            for (var column = 0; column < PickerColumns; column++)
            {
                var (r, c) = (row, column);
                var cell = new Border
                {
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(1.5),
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                    BorderBrush = faint,
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.Hand)
                };

                cell.PointerEntered += (_, _) => HighlightPicker(r, c);
                cell.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed)
                        return;

                    _tableFlyout?.Hide();
                    InsertTable(c + 1, r + 1);
                    e.Handled = true;
                };

                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
                _pickerCells[row, column] = cell;
            }
        }

        grid.PointerExited += (_, _) => HighlightPicker(-1, -1);
        _tableFlyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel { Children = { _pickerLabel, grid } }
        };

        TableButton.Flyout = _tableFlyout;
    }

    /// <summary>Lights the cells from the top-left to (<paramref name="row"/>, <paramref name="column"/>) and says what size that is.</summary>
    private void HighlightPicker(int row, int column)
    {
        var accent = this.TryFindResource("AccentBrush", ActualThemeVariant, out var a) && a is IBrush ab ? ab : Brushes.Orange;
        for (var r = 0; r < PickerRows; r++)
        {
            for (var c = 0; c < PickerColumns; c++)
                _pickerCells[r, c].Background = r <= row && c <= column ? accent : Brushes.Transparent;
        }

        if (_pickerLabel is not null)
            _pickerLabel.Text = row < 0 ? "Insert a table" : $"{column + 1} column{(column == 0 ? "" : "s")} × {row + 1} row{(row == 0 ? "" : "s")}";
    }

    /// <summary>Writes a table of <paramref name="columns"/> by <paramref name="rows"/> (the heading row counts) into the note, on lines of its own, and selects the first heading.</summary>
    private void InsertTable(int columns, int rows)
    {
        if (_viewModel is not { IsMarkdownDocument: true })
            return;

        var document = EditorBox.Document;
        var newline = document.LineCount > 1 && document.GetLineByNumber(1).DelimiterLength == 2 ? "\r\n" : "\n";
        var line = document.GetLineByOffset(EditorBox.CaretOffset);

        bool IsBlank(DocumentLine l) => string.IsNullOrWhiteSpace(document.GetText(l.Offset, l.Length));

        // A table needs a blank line before it and after it. On an empty line it goes there; otherwise after the line the caret is on.
        int offset, replace;
        string before;
        if (IsBlank(line))
        {
            offset = line.Offset;
            replace = line.Length;
            before = line.PreviousLine is { } previous && !IsBlank(previous) ? newline : string.Empty;
        }
        else
        {
            offset = line.EndOffset;
            replace = 0;
            before = newline + newline;
        }

        var after = line.NextLine is { } next && !IsBlank(next) ? newline : string.Empty;

        var headings = Enumerable.Range(1, columns).Select(i => $"Column {i}").ToArray();
        var widths = headings.Select(h => h.Length).ToArray();
        var lines = new List<string>
        {
            "| " + string.Join(" | ", headings) + " |",
            "| " + string.Join(" | ", widths.Select(w => new string('-', w))) + " |"
        };

        for (var i = 1; i < rows; i++)
            lines.Add("| " + string.Join(" | ", widths.Select(w => new string(' ', w))) + " |");

        document.Replace(offset, replace, before + string.Join(newline, lines) + after);

        // The first heading is selected, ready to be typed over.
        EditorBox.TextArea.Focus();
        EditorBox.Select(offset + before.Length + 2, headings[0].Length);
        EditorBox.TextArea.Caret.BringCaretToView();
    }

    /// <summary>
    /// Tab in a table goes to the next cell and Shift+Tab to the one before, with what is in the cell selected. Tab in the last cell
    /// adds a row. Returns true when the key was a table's, and so is done with.
    /// </summary>
    private bool OnTableKey(KeyEventArgs e)
    {
        if (e.Key != Key.Tab || (e.KeyModifiers & ~KeyModifiers.Shift) != 0 || _linkList is not null || _viewModel is not { IsMarkdownDocument: true })
            return false;

        var document = EditorBox.Document;

        // A selection over several lines is for indenting them.
        var selectionStart = EditorBox.SelectionStart;
        var selectionEnd = selectionStart + EditorBox.SelectionLength;
        var line = document.GetLineByOffset(selectionStart);
        if (selectionEnd > line.EndOffset || TableCells(document, line) is not { } cells)
            return false;

        var forward = !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var column = selectionStart - line.Offset;
        var current = cells.FindLastIndex(c => c.Start <= column);

        if (forward && current + 1 < cells.Count)
        {
            SelectCell(document, line, cells[current + 1]);
        }
        else if (forward)
        {
            // Past the last cell: the first cell of the next row of the table, or a new row if that was the last.
            var last = line;
            DocumentLine? target = null;
            for (var next = line.NextLine; next is not null && TableCells(document, next) is not null; next = next.NextLine)
            {
                last = next;
                if (!IsSeparatorRow(document, next))
                {
                    target = next;
                    break;
                }
            }

            if (target is not null)
            {
                SelectCell(document, target, TableCells(document, target)![0]);
            }
            else
            {
                var newline = line.DelimiterLength == 2 ? "\r\n" : "\n";
                var row = "|" + string.Join("|", cells.Select(c => new string(' ', Math.Max(c.End - c.Start, 2)))) + "|";
                document.Insert(last.EndOffset, newline + row);
                EditorBox.Select(last.EndOffset + newline.Length + 2, 0);
                EditorBox.TextArea.Caret.BringCaretToView();
            }
        }
        else if (current > 0)
        {
            SelectCell(document, line, cells[current - 1]);
        }
        else
        {
            // Before the first cell: the last cell of the row above.
            for (var previous = line.PreviousLine; previous is not null && TableCells(document, previous) is { } above; previous = previous.PreviousLine)
            {
                if (IsSeparatorRow(document, previous))
                    continue;

                SelectCell(document, previous, above[^1]);
                break;
            }
        }

        e.Handled = true;
        return true;
    }

    /// <summary>
    /// The cells of a table row, as positions in the line: from after one bar to the next. Null when the line isn't a row, which
    /// takes a bar to start it. A bar that is escaped with a backslash is part of the cell.
    /// </summary>
    private static List<(int Start, int End)>? TableCells(TextDocument document, DocumentLine line)
    {
        var text = document.GetText(line.Offset, line.Length);
        var trimmed = text.TrimEnd();
        if (!trimmed.TrimStart().StartsWith('|'))
            return null;

        var bars = new List<int>();
        for (var i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] == '|' && (i == 0 || trimmed[i - 1] != '\\'))
                bars.Add(i);
        }

        // A row needn't end with a bar: the end of the line closes the last cell.
        if (bars[^1] != trimmed.Length - 1)
            bars.Add(trimmed.Length);

        var cells = new List<(int Start, int End)>();
        for (var i = 0; i + 1 < bars.Count; i++)
            cells.Add((bars[i] + 1, bars[i + 1]));

        return cells.Count == 0 ? null : cells;
    }

    /// <summary>The row of dashes that sits under the headings.</summary>
    private static bool IsSeparatorRow(TextDocument document, DocumentLine line)
    {
        var text = document.GetText(line.Offset, line.Length);
        return text.Contains('-') && text.All(c => c is '|' or '-' or ':' or ' ' or '\t');
    }

    /// <summary>Selects what is in a cell without the spaces around it. An empty cell gets the caret just inside it.</summary>
    private void SelectCell(TextDocument document, DocumentLine line, (int Start, int End) cell)
    {
        var text = document.GetText(line.Offset, line.Length);
        var start = cell.Start;
        var end = Math.Min(cell.End, text.Length);
        while (start < end && char.IsWhiteSpace(text[start]))
            start++;

        while (end > start && char.IsWhiteSpace(text[end - 1]))
            end--;

        if (start == end)
            EditorBox.Select(line.Offset + Math.Min(cell.Start + 1, cell.End), 0);
        else
            EditorBox.Select(line.Offset + start, end - start);

        EditorBox.TextArea.Caret.BringCaretToView();
    }
}
