using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Selecting part of the grid to export: drag across cells (or Shift+click) for a block of them, Ctrl+click for one cell,
/// and click a column's letter or a row's number for the whole of it, with Ctrl or Shift for more than one. Escape clears it.
/// </summary>
public partial class TableEditorView
{
    private enum Picked
    {
        Nothing,
        Cells,
        Rows,
        Columns
    }

    private Picked _picked;

    /// <summary>What is selected is where these rows and columns cross.</summary>
    private readonly SortedSet<int> _rows = [];

    private readonly SortedSet<int> _columns = [];

    /// <summary>The cell a block is stretched from.</summary>
    private (int Row, int Column) _anchor;

    /// <summary>The row or column a run of them is stretched from.</summary>
    private int _line;

    /// <summary>The cell the mouse went down on, while it is down.</summary>
    private (int Row, int Column)? _dragFrom;

    private Button[] _rowHeaders = [];
    private Button[] _columnHeaders = [];

    /// <summary>
    /// Makes the menu entry that exports a table, given what to call it and the table to export. Without it nothing is
    /// offered.
    /// </summary>
    public Func<string, Func<MarkdownTable>, MenuItem>? Exporter { get; set; }

    private void SetUpSelection()
    {
        Cells.AddHandler(PointerPressedEvent, OnCellPressed, RoutingStrategies.Tunnel);
        // After the box has seen the move, so the text it selects on the way can be taken off again.
        Cells.AddHandler(PointerMovedEvent, OnCellDragged, RoutingStrategies.Bubble, handledEventsToo: true);
        Cells.AddHandler(PointerReleasedEvent, (_, _) => _dragFrom = null, RoutingStrategies.Bubble, handledEventsToo: true);
        Cells.AddHandler(ContextRequestedEvent, OnCellContext, RoutingStrategies.Tunnel);

        var menu = new MenuFlyout();
        menu.Opening += (_, _) => FillExportMenu(menu);
        menu.Items.Add(new MenuItem());
        ExportButton.Flyout = menu;
    }

    // ----- What is selected. -----

    private void Select(Picked kind, IEnumerable<int> rows, IEnumerable<int> columns)
    {
        // Copied first: what is passed in may be made from the sets being cleared.
        var (newRows, newColumns) = (rows.ToList(), columns.ToList());
        _rows.Clear();
        _columns.Clear();
        _rows.UnionWith(newRows);
        _columns.UnionWith(newColumns);
        _picked = _rows.Count == 0 || _columns.Count == 0 ? Picked.Nothing : kind;
        ShowSelection();
    }

    private void ClearPicked()
    {
        if (_picked != Picked.Nothing)
            Select(Picked.Nothing, [], []);
    }

    private static IEnumerable<int> Between(int a, int b) => Enumerable.Range(Math.Min(a, b), Math.Abs(a - b) + 1);

    private void SelectBlock((int Row, int Column) to) =>
        Select(Picked.Cells, Between(_anchor.Row, to.Row), Between(_anchor.Column, to.Column));

    private void SelectLines(Picked kind, IEnumerable<int> lines)
    {
        if (_table is null)
            return;

        if (kind == Picked.Rows)
            Select(kind, lines, Enumerable.Range(0, _table.ColumnCount));
        else
            Select(kind, Enumerable.Range(0, _table.RowCount), lines);
    }

    private void ShowSelection()
    {
        for (var row = 0; row < _boxes.GetLength(0); row++)
        {
            for (var column = 0; column < _boxes.GetLength(1); column++)
                _boxes[row, column].Classes.Set("selected", _picked != Picked.Nothing && _rows.Contains(row) && _columns.Contains(column));
        }

        for (var i = 0; i < _rowHeaders.Length; i++)
            _rowHeaders[i].Classes.Set("selected", _picked == Picked.Rows && _rows.Contains(i));

        for (var i = 0; i < _columnHeaders.Length; i++)
            _columnHeaders[i].Classes.Set("selected", _picked == Picked.Columns && _columns.Contains(i));
    }

    // ----- Cells with the mouse. -----

    private static (int Row, int Column)? CellOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<TextBox>().FirstOrDefault()?.Tag is ValueTuple<int, int> cell
            ? cell
            : null;

    private (int Row, int Column)? CellAt(Point point)
    {
        foreach (var box in _boxes)
        {
            if (box.Bounds.Contains(point) && box.Tag is ValueTuple<int, int> cell)
                return cell;
        }

        return null;
    }

    private void OnCellPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Cells).Properties.IsLeftButtonPressed || CellOf(e.Source) is not { } cell)
            return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            _anchor = cell;
            SelectBlock(cell);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && cell != _anchor)
        {
            SelectBlock(cell);
        }
        else
        {
            // An ordinary click is for typing. Shift+click in the same cell selects its text, as ever.
            ClearPicked();
            _anchor = cell;
            _dragFrom = cell;
            return;
        }

        _dragFrom = _anchor;
        var box = _boxes[cell.Row, cell.Column];
        box.Focus();
        box.ClearSelection();
        e.Handled = true;
    }

    /// <summary>A drag that leaves the cell it started in selects cells rather than text.</summary>
    private void OnCellDragged(object? sender, PointerEventArgs e)
    {
        if (_dragFrom is not { } from || _table is null)
            return;

        if (!e.GetCurrentPoint(Cells).Properties.IsLeftButtonPressed)
        {
            _dragFrom = null;
            return;
        }

        if (CellAt(e.GetPosition(Cells)) is { } over && (over != from || _picked == Picked.Cells))
            SelectBlock(over);

        if (_picked == Picked.Cells)
            _boxes[from.Row, from.Column].ClearSelection();
    }

    /// <summary>Right-clicking a selected cell offers to export; any other cell has its usual menu for text.</summary>
    private void OnCellContext(object? sender, ContextRequestedEventArgs e)
    {
        if (CellOf(e.Source) is not { } cell || _picked == Picked.Nothing || !_rows.Contains(cell.Row) || !_columns.Contains(cell.Column))
            return;

        var menu = new MenuFlyout();
        FillExportMenu(menu);
        // From the grid, not the cell: a menu opened on a cell takes on the cell's text alignment.
        menu.ShowAt(Cells, showAtPointer: true);
        e.Handled = true;
    }

    // ----- Rows and columns by their numbers and letters. -----

    /// <summary>
    /// A click selects the row or column and opens its menu. With Ctrl it is added or taken away, and with Shift everything
    /// from the last one is selected; neither opens the menu, which would be in the way of picking the next.
    /// </summary>
    private void SetUpHeader(Button header, Picked kind, int index)
    {
        header.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed)
                return;

            var lines = kind == Picked.Rows ? _rows : _columns;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                SelectLines(kind, Between(_picked == kind ? _line : index, index));
            }
            else if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                var had = _picked == kind ? lines.ToList() : [];
                if (!had.Remove(index))
                    had.Add(index);

                _line = index;
                SelectLines(kind, had);
            }
            else
            {
                PickLine(kind, index);
                return;
            }

            header.Focus();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        header.ContextRequested += (_, e) =>
        {
            PickLine(kind, index);
            header.Flyout?.ShowAt(header);
            e.Handled = true;
        };
    }

    /// <summary>Selects one row or column, unless it is already among those selected.</summary>
    private void PickLine(Picked kind, int index)
    {
        if (_picked == kind && (kind == Picked.Rows ? _rows : _columns).Contains(index))
            return;

        _line = index;
        SelectLines(kind, [index]);
    }

    // ----- Exporting. -----

    private MenuItem? ExportSelectionItem()
    {
        if (_table is null || Exporter is null || _forFile || _picked == Picked.Nothing)
            return null;

        var header = _picked switch
        {
            Picked.Rows => _rows.Count == 1 ? "Export row" : "Export selected rows",
            Picked.Columns => _columns.Count == 1 ? "Export column" : "Export selected columns",
            _ => _rows.Count * _columns.Count == 1 ? "Export cell" : "Export selected cells"
        };

        // Taken now: choosing from the menu must export what was selected when it opened.
        var (rows, columns) = (_rows.ToList(), _columns.ToList());
        return Exporter(header, () => _table!.Part(rows, columns));
    }

    /// <summary>The selection, if there is one, and the whole table.</summary>
    private void FillExportMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        if (_table is null || Exporter is null || _forFile)
            return;

        var whole = Exporter("Export table", () => _table!.Clone());
        if (ExportSelectionItem() is { } selection)
        {
            menu.Items.Add(selection);
            menu.Items.Add(whole);
            return;
        }

        // With nothing selected there is no need to ask which: just the ways to export the table.
        var formats = whole.Items.OfType<MenuItem>().ToList();
        whole.Items.Clear();
        foreach (var format in formats)
            menu.Items.Add(format);
    }
}
