using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ColorTextBlock.Avalonia;
using AvaloniaEdit.Document;
using Jot.Services.Export;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Tables in a note, so they aren't typed out by hand: while editing, a button that offers a grid to pick a size from for a new
/// table, or opens the table the cursor is in as a grid of boxes (<see cref="TableEditorView"/>), and Tab / Shift+Tab to move
/// between the cells of a table in the text (Tab in the last cell adds a row). In the formatted view, right-clicking a table
/// offers to edit it, and the same grid opens; clicking a cell edits the table where it stands (ProjectView.TableInNote.cs).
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

        TableButton.Click += (_, _) => OnTableButton();
        EditorBox.TextArea.Caret.PositionChanged += (_, _) => UpdateTableButton();
        TableEditor.Changed += table =>
        {
            if (_fileTableOpen)
                OnFileTableChanged(table);
            else
                WriteTable(string.Join(Newline(), table.Write()));
        };
        TableEditor.Closed += OnTableEditorClosed;
        TableEditor.Inserts = this;
        TableEditor.Exporter = (header, table) => ExportItem(header, () => PartToExport(table()));
    }

    // ----- The grid editor, and where in the note the table it is changing is. -----

    private int _tableAt;
    private string _tableAsFound = string.Empty;
    private string _tableAsInNote = string.Empty;
    private string _tableUnchanged = string.Empty;
    private bool _tableWritten;

    /// <summary>How far down the formatted view was, when the grid was opened from it and so goes back to it. Null otherwise.</summary>
    private Vector? _previewToReturnTo;

    private string Newline() => EditorBox.Document is { LineCount: > 1 } document && document.GetLineByNumber(1).DelimiterLength == 2 ? "\r\n" : "\n";

    /// <summary>The table the cursor is in, or null.</summary>
    private TableInNote? TableAtCaret()
    {
        if (_viewModel is not { IsMarkdownDocument: true })
            return null;

        var document = EditorBox.Document;
        var line = document.GetLineByOffset(EditorBox.CaretOffset);

        // Most lines have no bar, and then there is no need to look through the note.
        if (!document.GetText(line.Offset, line.Length).Contains('|'))
            return null;

        var lines = document.Lines.Select(x => document.GetText(x.Offset, x.Length)).ToList();
        return MarkdownTable.Find(lines, line.LineNumber - 1);
    }

    private void UpdateTableButton()
    {
        var inTable = TableAtCaret() is not null;
        TableButtonText.Text = inTable ? "Edit table" : "Table";
        ToolTip.SetTip(TableButton, inTable ? "Edit this table as a grid" : "Insert a table");
    }

    private void OnTableButton()
    {
        if (TableAtCaret() is { } table)
            OpenTableEditor(table);
        else
            _tableFlyout?.ShowAt(TableButton);
    }

    /// <summary>The table of the note at a place in the formatted view, and the cell of it there, or null.</summary>
    private (int Table, int Row, int Column)? TableAt(object? source)
    {
        var ancestors = (source as Visual)?.GetSelfAndVisualAncestors().ToList() ?? [];
        if (ancestors.OfType<Border>().FirstOrDefault(x => x.Classes.Contains("Table")) is not { } drawn
            || drawn.GetVisualDescendants().OfType<CTextBlock>().Select(x => x.Tag).OfType<NoteInlines.TableMark>().FirstOrDefault() is not { } mark)
            return null;

        // Each cell is placed in the table's grid by row, the headings being row 0, and by column.
        var cell = ancestors.OfType<Control>().FirstOrDefault(x => x.Parent is Grid grid && grid.Classes.Contains("Table"));
        return (mark.Table, cell is null ? 0 : Grid.GetRow(cell), cell is null ? 0 : Grid.GetColumn(cell));
    }

    /// <summary>
    /// Opens a table clicked in the formatted view in the grid. The grid changes the editor's text, so the note is switched to
    /// editing behind it, and back to the formatted view when the grid is closed.
    /// </summary>
    private async Task EditTableFromPreviewAsync(int table, int row, int column)
    {
        // A file that is a table (.csv) has its grid opened straight away: there is no note text behind it.
        if (_viewModel is { ShowsTable: true })
        {
            await OpenFileTableAsync(row, column);
            return;
        }

        if (_viewModel is not { IsRenderedView: true } viewModel)
            return;

        var path = viewModel.DocumentPath;
        var scrolled = NoteViewer.ScrollValue;
        ClearNoteSelection();
        await viewModel.ToggleEdit();
        if (_viewModel != viewModel || viewModel.DocumentPath != path || !viewModel.IsEditing)
            return;

        var document = EditorBox.Document;
        var lines = document.Lines.Select(x => document.GetText(x.Offset, x.Length)).ToList();
        if (MarkdownTable.FindAll(lines).ElementAtOrDefault(table) is not { } found)
        {
            await viewModel.ToggleEdit();
            return;
        }

        EditorBox.CaretOffset = document.GetLineByNumber(found.FirstLine + 1).Offset;
        OpenTableEditor(found, (row, column));
        _previewToReturnTo = scrolled;
    }

    private async Task ReturnToPreviewAsync(Vector scrolled)
    {
        // Saved on the way. If it can't be, the note stays in the editor with the reason shown.
        if (_viewModel is not { IsEditing: true } viewModel)
            return;

        await viewModel.ToggleEdit();

        // Posted, to come after the note has been drawn again.
        if (!viewModel.IsEditing)
            Dispatcher.UIThread.Post(() => NoteViewer.ScrollValue = scrolled, DispatcherPriority.Background);
    }

    /// <param name="cell">The cell to start in. Without it, the one the cursor is in.</param>
    private void OpenTableEditor(TableInNote found, (int Row, int Column)? cell = null)
    {
        _previewToReturnTo = null;
        var document = EditorBox.Document;
        var caret = document.GetLocation(EditorBox.CaretOffset);
        var first = document.GetLineByNumber(found.FirstLine + 1);
        var last = document.GetLineByNumber(found.FirstLine + found.LineCount);

        _tableAt = first.Offset;
        _tableAsFound = _tableAsInNote = document.GetText(first.Offset, last.EndOffset - first.Offset);
        _tableUnchanged = string.Join(Newline(), found.Table.Write());
        _tableWritten = false;

        // The cell the cursor was in is the one it starts in. The row of dashes counts as the headings.
        var line = caret.Line - 1 - found.FirstLine;
        var cells = TableCells(document, document.GetLineByNumber(caret.Line));
        var column = cells?.FindLastIndex(c => c.Start <= caret.Column - 1) ?? 0;
        TableEditor.Open(found.Table, cell?.Row ?? Math.Max(line - 1, 0), cell?.Column ?? Math.Max(column, 0));
    }

    /// <summary>
    /// Puts the table as it now is in place of the one in the note. Done at every change, so it is saved like anything typed, and
    /// all of it is one step to the editor's own undo.
    /// </summary>
    private void WriteTable(string text)
    {
        // Back to how it was opened: the note's own text, however it was spaced.
        if (text == _tableUnchanged)
            text = _tableAsFound;

        if (text == _tableAsInNote)
            return;

        var document = EditorBox.Document;
        if (_tableAt + _tableAsInNote.Length > document.TextLength || document.GetText(_tableAt, _tableAsInNote.Length) != _tableAsInNote)
        {
            TableEditor.Dismiss();
            ChecklistEditor.Dismiss();
            _viewModel?.ShowToast("The note changed while it was being edited here, so this has closed. The note is as it now is.");
            return;
        }

        if (_tableWritten)
            document.UndoStack.StartContinuedUndoGroup();
        else
            document.UndoStack.StartUndoGroup();

        try
        {
            document.Replace(_tableAt, _tableAsInNote.Length, text);
        }
        finally
        {
            document.UndoStack.EndUndoGroup();
        }

        _tableAsInNote = text;
        _tableWritten = true;
    }

    private void OnTableEditorClosed(bool keep)
    {
        if (_fileTableOpen)
        {
            OnFileTableClosed(keep);
            return;
        }

        if (!keep)
            WriteTable(_tableAsFound);

        EditorBox.TextArea.Focus();
        EditorBox.CaretOffset = Math.Min(_tableAt, EditorBox.Document.TextLength);
        EditorBox.TextArea.Caret.BringCaretToView();
        UpdateTableButton();

        if (_previewToReturnTo is { } scrolled)
        {
            _previewToReturnTo = null;
            _ = ReturnToPreviewAsync(scrolled);
        }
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

        var headings = Enumerable.Range(1, columns).Select(i => $"Column {i}").ToArray();
        var widths = headings.Select(h => h.Length).ToArray();
        var lines = new List<string>
        {
            "| " + string.Join(" | ", headings) + " |",
            "| " + string.Join(" | ", widths.Select(w => new string('-', w))) + " |"
        };

        for (var i = 1; i < rows; i++)
            lines.Add("| " + string.Join(" | ", widths.Select(w => new string(' ', w))) + " |");

        // A new table opens straight in the grid, with the first heading selected to be typed over.
        EditorBox.CaretOffset = PlaceTable(lines) + 2;
        EditorBox.TextArea.Caret.BringCaretToView();
        if (TableAtCaret() is { } table)
            OpenTableEditor(table);
    }

    /// <summary>
    /// Puts a table's lines into the note by the cursor, with the blank line a table needs before and after it: on an empty
    /// line it goes there, otherwise after the line the cursor is on. Gives where the table starts.
    /// </summary>
    private int PlaceTable(IReadOnlyList<string> lines)
    {
        var document = EditorBox.Document;
        var newline = Newline();
        var line = document.GetLineByOffset(EditorBox.CaretOffset);

        bool IsBlank(DocumentLine l) => string.IsNullOrWhiteSpace(document.GetText(l.Offset, l.Length));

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
        document.Replace(offset, replace, before + string.Join(newline, lines) + after);
        return offset + before.Length;
    }

    /// <summary>
    /// Pastes cells copied from a spreadsheet: into the cells of the table the cursor is in, from that cell on, or as a new
    /// table, the first row being its headings. A single cell is just its text. One step to undo. False when the text isn't
    /// cells, or the cursor is in code, and so it should be pasted as it is.
    /// </summary>
    private bool PasteCells(string text, bool fromSpreadsheet)
    {
        if (CopiedCells.Read(text, fromSpreadsheet) is not { } cells)
            return false;

        var document = EditorBox.Document;
        var lines = document.Lines.Select(x => document.GetText(x.Offset, x.Length)).ToList();
        // Whether what follows this line is code: so on the line that opens a block, but not on the one that closes it.
        if (MarkdownSelection.FenceAt(lines, document.GetLineByOffset(EditorBox.SelectionStart).LineNumber) is not null)
            return false;

        if (cells is [[var only]])
        {
            InsertText(only);
            return true;
        }

        using (document.RunUpdate())
        {
            if (TableAtCaret() is { } found)
            {
                PasteIntoTable(found, cells);
            }
            else
            {
                if (EditorBox.SelectionLength > 0)
                    EditorBox.TextArea.Selection.ReplaceSelectionWithText(string.Empty);

                var table = MarkdownTable.FromCells(cells).Write();
                var start = PlaceTable(table);
                EditorBox.Select(start + string.Join(Newline(), table).Length, 0);
            }
        }

        EditorBox.TextArea.Focus();
        EditorBox.TextArea.Caret.BringCaretToView();
        UpdateTableButton();
        return true;
    }

    private void PasteIntoTable(TableInNote found, List<List<string>> cells)
    {
        var document = EditorBox.Document;
        var caret = document.GetLocation(EditorBox.SelectionStart);

        // The row of dashes counts as the first row under the headings.
        var line = caret.Line - 1 - found.FirstLine;
        var row = line == 0 ? 0 : Math.Max(line - 1, 1);
        var column = TableCells(document, document.GetLineByNumber(caret.Line))?.FindLastIndex(c => c.Start <= caret.Column - 1) ?? 0;
        found.Table.Paste(row, Math.Max(column, 0), cells);

        var first = document.GetLineByNumber(found.FirstLine + 1);
        var last = document.GetLineByNumber(found.FirstLine + found.LineCount);
        var written = string.Join(Newline(), found.Table.Write());
        var offset = first.Offset;
        EditorBox.Select(offset, 0);
        document.Replace(offset, last.EndOffset - offset, written);
        EditorBox.Select(offset + written.Length, 0);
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
