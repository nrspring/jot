using Avalonia;
using Avalonia.Controls;
using Jot.App.Support.Styles;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>Inserts that depend on the note and its project.</summary>
public interface ICellInserts
{
    /// <summary>Asks for picture files, saves them for the note and gives the Markdown for each.</summary>
    Task<IReadOnlyList<string>> ChoosePictures();

    /// <summary>The same for the pictures on the clipboard.</summary>
    Task<IReadOnlyList<string>> ClipboardPictures();

    /// <summary>Copies files dragged in and gives the Markdown for each.</summary>
    IReadOnlyList<string> AddDroppedFiles(IReadOnlyList<string> paths);

    /// <summary>Asks where a link should lead and gives its Markdown, or null.</summary>
    Task<string?> ChooseLink(string words);

    /// <summary>The files of the pictures some Markdown shows.</summary>
    IReadOnlyList<string> PictureFiles(string markdown);
}

/// <summary>
/// A table of a note as a grid of boxes, to change its cells, rows and columns without typing bars and dashes. It works on the
/// table it is given and says when that has changed; putting it in the note is the work of whoever opened it. It is a box over
/// the note, or stands in the formatted view in place of the table clicked there (<see cref="ShowInline"/>).
/// </summary>
public partial class TableEditorView : UserControl
{
    private MarkdownTable? _table;
    private TextBox[,] _boxes = new TextBox[0, 0];

    /// <summary>The cell last in use, which the buttons over the grid act on.</summary>
    private (int Row, int Column) _cell;

    /// <summary>The cell being typed in. All of that typing is undone in one step.</summary>
    private (int Row, int Column)? _typing;

    private readonly Stack<(MarkdownTable Table, (int Row, int Column) Cell)> _undo = new();
    private readonly Stack<(MarkdownTable Table, (int Row, int Column) Cell)> _redo = new();
    private string _asOpened = string.Empty;
    private bool _confirmingCancel;

    /// <summary>Small copies of the pictures in the cells, by file, kept while the grid is open.</summary>
    private readonly Dictionary<string, Bitmap?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);

    public TableEditorView()
    {
        InitializeComponent();
        Hint.Text = NoteHint;
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

        AddRowButton.Click += (_, _) => AddRow(_cell.Row + 1);
        AddColumnButton.Click += (_, _) => AddColumn(_cell.Column + 1);
        UndoButton.Click += (_, _) => Step(_undo, _redo);
        RedoButton.Click += (_, _) => Step(_redo, _undo);
        CancelButton.Click += (_, _) => Cancel();
        DoneButton.Click += (_, _) => Close(keep: true);
        PictureButton.Click += (_, _) => _ = AddPictureAsync();
        LinkButton.Click += (_, _) => _ = AddLinkAsync();
        BuildAlignMenu();
        SetUpSelection();

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnDrop, handledEventsToo: true);
    }

    /// <summary>Where pictures and links come from. Without it the grid offers neither.</summary>
    public ICellInserts? Inserts { get; set; }

    private const string NoteHint = "Tab, Enter and the arrows move between cells. Shift+Enter starts a new line in a cell. Paste spreadsheet cells or pictures, or drop files onto a cell. To export part of the table, drag across cells, or click a letter or number (Ctrl or Shift for more).";
    private const string FileHint = "Tab, Enter and the arrows move between cells. Shift+Enter starts a new line in a cell. Cells copied from a spreadsheet can be pasted. The first row is the headings.";

    private bool _forFile;

    /// <summary>
    /// True when the grid is changing a file's table (a .csv file) and not a table in a note. A file's cells are plain text:
    /// they have no alignment, pictures or links, and nothing to export, so the grid offers none of those.
    /// </summary>
    public bool ForFile
    {
        get => _forFile;
        set
        {
            _forFile = value;
            AlignButton.IsVisible = PictureButton.IsVisible = LinkButton.IsVisible = ExportButton.IsVisible = !value;
            Hint.Text = value ? FileHint : NoteHint;
        }
    }

    /// <summary>The table was changed.</summary>
    public event Action<MarkdownTable>? Changed;

    /// <summary>The grid was closed with Done (true) or Cancel (false).</summary>
    public event Action<bool>? Closed;

    public bool IsOpen => _table is not null;

    private bool _inline;

    /// <summary>
    /// Makes this part of the page rather than a box over it: as tall as the table, with the buttons under it. There is no
    /// Cancel, as the note changes along with the table; Undo takes changes back.
    /// </summary>
    /// <param name="width">How wide the page is, which the columns share as those of a drawn table do.</param>
    public void ShowInline(double width)
    {
        _inline = true;
        _inlineWidth = width;
        Scrim.Classes.Clear();
        Scrim.Padding = default;
        Card.Classes.Clear();
        CancelButton.IsVisible = Hint.IsVisible = false;
        ToolTip.SetTip(DoneButton, "Finish editing (Esc)");
        Scroller.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        Cells.Margin = new Thickness(0, 0, 0, 6);
        Grid.SetRow(Toolbar, 2);
        Scroller.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged)
                return;

            _inlineWidth = e.NewSize.Width;
            FitColumns();
        };
    }

    private double _inlineWidth;

    /// <summary>In the page, shares the width out evenly between the columns. With too many for that they scroll, as in the box.</summary>
    private void FitColumns()
    {
        if (!_inline || _table is not { } table)
            return;

        double WidthOf(Control edge)
        {
            edge.Measure(Size.Infinity);
            return edge.DesiredSize.Width;
        }

        var edges = WidthOf(_rowHeaders[^1]) + Cells.Children.OfType<Button>().Where(x => Grid.GetColumn(x) == table.ColumnCount + 1).Sum(WidthOf);
        var width = Math.Floor((_inlineWidth - edges - 2) / table.ColumnCount);
        foreach (var box in _boxes)
        {
            if (width >= NarrowestShared)
            {
                box.Width = box.MaxWidth = width;
            }
            else
            {
                box.ClearValue(WidthProperty);
                box.ClearValue(MaxWidthProperty);
            }
        }
    }

    /// <summary>As narrow as a cell gets in the box.</summary>
    private const double NarrowestShared = 110;

    /// <summary>The cells as they read, for selecting and copying with the text around them.</summary>
    public string AsText => _table is not { } table
        ? string.Empty
        : string.Join('\n', Enumerable.Range(0, table.RowCount).Select(r => string.Join('\t', Enumerable.Range(0, table.ColumnCount).Select(c => table[r, c]))));

    /// <summary>Where a cell is, for lining the grid up with the table it stands in for.</summary>
    public Control? CellBox(int row, int column) =>
        row < _boxes.GetLength(0) && column < _boxes.GetLength(1) ? _boxes[row, column] : null;

    /// <summary>Selects everything in the cell last in use.</summary>
    public void SelectCell() => Go(_cell.Row, _cell.Column);

    /// <param name="caret">Where in the cell the cursor goes. Without it, everything in the cell is selected.</param>
    public void Open(MarkdownTable table, int row, int column, int? caret = null)
    {
        _table = table.Clone();
        _asOpened = Written(_table);
        _undo.Clear();
        _redo.Clear();
        _typing = null;
        _picked = Picked.Nothing;
        IsVisible = true;
        Build();
        UpdateButtons();

        // Posted, because the boxes only take the cursor once they have been shown.
        _cell = Within(row, column);
        Dispatcher.UIThread.Post(() => Go(_cell.Row, _cell.Column, caret), DispatcherPriority.Input);
    }

    /// <summary>Takes the grid away without saying anything, because what it was changing has gone.</summary>
    public void Dismiss()
    {
        _table = null;
        IsVisible = false;
        _boxes = new TextBox[0, 0];
        _rowHeaders = [];
        _columnHeaders = [];
        _picked = Picked.Nothing;
        _dragFrom = null;
        Cells.Children.Clear();
        foreach (var thumbnail in _thumbnails.Values)
            thumbnail?.Dispose();

        _thumbnails.Clear();
        _undo.Clear();
        _redo.Clear();
    }

    private void Close(bool keep)
    {
        if (_table is null)
            return;

        Dismiss();
        Closed?.Invoke(keep);
    }

    /// <summary>Throwing changes away takes a second press.</summary>
    private void Cancel()
    {
        if (_table is null)
            return;

        if (_inline)
        {
            Close(keep: true);
            return;
        }

        if (_confirmingCancel || Written(_table) == _asOpened)
        {
            Close(keep: false);
            return;
        }

        _confirmingCancel = true;
        CancelButton.Content = "Discard changes?";
        CancelButton.Foreground = this.TryFindResource("NegativeBrush", ActualThemeVariant, out var brush) ? brush as IBrush : Brushes.IndianRed;
    }

    private static string Written(MarkdownTable table) => string.Join('\n', table.Write());

    private (int Row, int Column) Within(int row, int column) =>
        _table is null ? (0, 0) : (Math.Clamp(row, 0, _table.RowCount - 1), Math.Clamp(column, 0, _table.ColumnCount - 1));

    // ----- Changes. -----

    /// <summary>Makes a change to the shape of the table or to several cells, and puts the cursor in a cell of the result.</summary>
    private void Change(Action<MarkdownTable> change, int row, int column)
    {
        if (_table is null)
            return;

        var before = _table.Clone();
        change(_table);
        _typing = null;
        if (Written(before) != Written(_table))
        {
            _undo.Push((before, _cell));
            _redo.Clear();
            Build();
            Announce();
        }

        Go(row, column);
    }

    private void Step(Stack<(MarkdownTable Table, (int Row, int Column) Cell)> from, Stack<(MarkdownTable Table, (int Row, int Column) Cell)> to)
    {
        if (_table is null || !from.TryPop(out var state))
            return;

        to.Push((_table, _cell));
        _table = state.Table;
        _typing = null;
        Build();
        Announce();
        Go(state.Cell.Row, state.Cell.Column);
    }

    private void Announce()
    {
        UpdateButtons();
        Changed?.Invoke(_table!);
    }

    private void UpdateButtons()
    {
        UndoButton.IsEnabled = _undo.Count > 0;
        RedoButton.IsEnabled = _redo.Count > 0;
        _confirmingCancel = false;
        CancelButton.Content = "Cancel";
        CancelButton.ClearValue(ForegroundProperty);
    }

    private void OnTyped(TextBox box, int row, int column)
    {
        // Not a box of a grid that has since been built again.
        if (_table is null || row >= _boxes.GetLength(0) || column >= _boxes.GetLength(1) || _boxes[row, column] != box)
            return;

        var text = (box.Text ?? string.Empty).ReplaceLineEndings("\n");
        if (text == _table[row, column])
            return;

        if (_typing != (row, column))
        {
            _undo.Push((_table.Clone(), (row, column)));
            _redo.Clear();
            _typing = (row, column);
        }

        _table[row, column] = text;
        ClearPicked();
        ShowPictures(box);
        Announce();
    }

    private void AddRow(int index)
    {
        var at = Math.Max(index, 1);
        Change(t => t.InsertRow(at), at, _cell.Column);
    }

    private void AddColumn(int index) => Change(t => t.InsertColumn(index), _cell.Row, index);

    // ----- The grid. -----

    private void Build()
    {
        var table = _table!;
        Cells.Children.Clear();
        Cells.RowDefinitions.Clear();
        Cells.ColumnDefinitions.Clear();

        // One more each way for the letters and numbers, and one more for the buttons that add at the end.
        for (var i = 0; i < table.RowCount + 2; i++)
            Cells.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var i = 0; i < table.ColumnCount + 2; i++)
            Cells.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        _picked = Picked.Nothing;
        _columnHeaders = new Button[table.ColumnCount];
        _rowHeaders = new Button[table.RowCount];
        for (var column = 0; column < table.ColumnCount; column++)
        {
            var header = Edge(ColumnName(column) + " ▾", "Column " + ColumnName(column), ColumnMenu(column));
            SetUpHeader(header, Picked.Columns, column);
            _columnHeaders[column] = header;
            Place(header, 0, column + 1);
        }

        _boxes = new TextBox[table.RowCount, table.ColumnCount];
        for (var row = 0; row < table.RowCount; row++)
        {
            var header = Edge(row == 0 ? "▾" : $"{row} ▾", row == 0 ? "Headings" : $"Row {row}", RowMenu(row));
            SetUpHeader(header, Picked.Rows, row);
            _rowHeaders[row] = header;
            Place(header, row + 1, 0);
            for (var column = 0; column < table.ColumnCount; column++)
                Place(Box(row, column), row + 1, column + 1);
        }

        var addColumn = Edge("+", "Add a column at the end", null);
        addColumn.Click += (_, _) => AddColumn(_table!.ColumnCount);
        Place(addColumn, 0, table.ColumnCount + 1);

        var addRow = Edge("+", "Add a row at the end", null);
        addRow.Click += (_, _) => AddRow(_table!.RowCount);
        Place(addRow, table.RowCount + 1, 0);
        FitColumns();
    }

    private void Place(Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Cells.Children.Add(control);
    }

    /// <summary>"A" to "Z", then "AA" and on, as a spreadsheet names its columns.</summary>
    private static string ColumnName(int column) =>
        (column >= 26 ? ColumnName(column / 26 - 1) : string.Empty) + (char)('A' + column % 26);

    private static Button Edge(string text, string tip, MenuFlyout? menu)
    {
        var button = new Button { Content = text, Flyout = menu, Classes = { "ghost", "edge" } };
        ToolTip.SetTip(button, tip);
        return button;
    }

    private TextBox Box(int row, int column)
    {
        var box = new TextBox
        {
            Text = _table![row, column],
            AcceptsReturn = true,
            IsUndoEnabled = false,
            TextAlignment = _table.Alignment(column) switch
            {
                ColumnAlignment.Center => TextAlignment.Center,
                ColumnAlignment.Right => TextAlignment.Right,
                _ => TextAlignment.Left
            },
            Tag = (row, column),
            Classes = { "cell" }
        };

        if (row == 0)
            box.Classes.Add("heading");

        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                OnTyped(box, row, column);
        };
        box.GotFocus += (_, _) => _cell = (row, column);
        box.LostFocus += (_, _) => _typing = null;
        box.PastingFromClipboard += (_, e) =>
        {
            e.Handled = true;
            _ = PasteAsync(box, row, column);
        };

        _boxes[row, column] = box;
        ShowPictures(box);
        return box;
    }

    /// <summary>Puts the cursor in a cell: with what is in it selected, or at <paramref name="caret"/>.</summary>
    private void Go(int row, int column, int? caret = null)
    {
        if (_table is null || _boxes.Length == 0)
            return;

        _cell = Within(row, column);
        _anchor = _cell;
        ClearPicked();
        var box = _boxes[_cell.Row, _cell.Column];
        box.Focus(NavigationMethod.Tab);
        if (caret is { } at)
        {
            box.CaretIndex = Math.Clamp(at, 0, box.Text?.Length ?? 0);
            box.ClearSelection();
        }
        else
        {
            box.SelectAll();
        }

        Dispatcher.UIThread.Post(() => box.BringIntoView(), DispatcherPriority.Background);
    }

    // ----- Menus. -----

    private static MenuItem Item(string header, Action click, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    private static MenuItem AlignItem(string header, bool isCurrent, Action click)
    {
        var item = Item(header, click);
        item.ToggleType = MenuItemToggleType.Radio;
        item.IsChecked = isCurrent;
        return item;
    }

    private IEnumerable<MenuItem> AlignItems(Func<int> column)
    {
        var current = _table?.Alignment(column()) ?? ColumnAlignment.None;
        MenuItem Choice(string header, ColumnAlignment alignment) =>
            AlignItem(header, current == alignment, () => Change(t => t.Align(column(), alignment), _cell.Row, column()));

        return
        [
            Choice("Align left", ColumnAlignment.Left),
            Choice("Align centre", ColumnAlignment.Center),
            Choice("Align right", ColumnAlignment.Right),
            Choice("No alignment", ColumnAlignment.None)
        ];
    }

    private void BuildAlignMenu()
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var item in AlignItems(() => _cell.Column))
                menu.Items.Add(item);
        };
        AlignButton.Flyout = menu;
    }

    private MenuFlyout ColumnMenu(int column)
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            var table = _table!;
            var row = _cell.Row;
            menu.Items.Clear();
            PickLine(Picked.Columns, column);
            if (ExportSelectionItem() is { } export)
            {
                // No picture here: these menus have none, and it would push every choice across.
                export.Icon = null;
                menu.Items.Add(export);
                menu.Items.Add(new Separator());
            }

            if (!_forFile)
            {
                foreach (var item in AlignItems(() => column))
                    menu.Items.Add(item);

                menu.Items.Add(new Separator());
            }

            menu.Items.Add(Item("Sort A to Z", () => Change(t => t.Sort(column, descending: false), 1, column), table.RowCount > 2));
            menu.Items.Add(Item("Sort Z to A", () => Change(t => t.Sort(column, descending: true), 1, column), table.RowCount > 2));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Insert column left", () => Change(t => t.InsertColumn(column), row, column)));
            menu.Items.Add(Item("Insert column right", () => Change(t => t.InsertColumn(column + 1), row, column + 1)));
            menu.Items.Add(Item("Move left", () => Change(t => t.MoveColumn(column, -1), row, column - 1), column > 0));
            menu.Items.Add(Item("Move right", () => Change(t => t.MoveColumn(column, 1), row, column + 1), column < table.ColumnCount - 1));
            menu.Items.Add(Item("Duplicate column", () => Change(t => t.DuplicateColumn(column), row, column + 1)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Delete column", () => Change(t => t.DeleteColumn(column), row, column), table.ColumnCount > 1).AsDanger());
        };

        // A flyout with nothing in it doesn't open.
        menu.Items.Add(new MenuItem());
        return menu;
    }

    private MenuFlyout RowMenu(int row)
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            var table = _table!;
            var column = _cell.Column;
            menu.Items.Clear();
            PickLine(Picked.Rows, row);
            if (ExportSelectionItem() is { } export)
            {
                // No picture here: these menus have none, and it would push every choice across.
                export.Icon = null;
                menu.Items.Add(export);
                menu.Items.Add(new Separator());
            }

            // The headings stay where they are.
            if (row > 0)
                menu.Items.Add(Item("Insert row above", () => Change(t => t.InsertRow(row), row, column)));

            menu.Items.Add(Item("Insert row below", () => Change(t => t.InsertRow(row + 1), row + 1, column)));
            if (row > 0)
            {
                menu.Items.Add(Item("Move up", () => Change(t => t.MoveRow(row, -1), row - 1, column), row > 1));
                menu.Items.Add(Item("Move down", () => Change(t => t.MoveRow(row, 1), row + 1, column), row < table.RowCount - 1));
            }

            menu.Items.Add(Item("Duplicate row", () => Change(t => t.DuplicateRow(row), row + 1, column)));
            if (row > 0)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("Delete row", () => Change(t => t.DeleteRow(row), row, column)).AsDanger());
            }
        };

        menu.Items.Add(new MenuItem());
        return menu;
    }

    // ----- Pictures and links. -----

    /// <summary>Whether the box is still the cell it was, after waiting for a dialog during which the grid may have closed or changed.</summary>
    private bool Still(TextBox box, int row, int column) =>
        _table is not null && row < _boxes.GetLength(0) && column < _boxes.GetLength(1) && _boxes[row, column] == box;

    private async Task AddPictureAsync()
    {
        if (Inserts is null || _table is null)
            return;

        var (row, column) = _cell;
        var box = _boxes[row, column];
        InsertFiles(box, row, column, await Inserts.ChoosePictures());
    }

    /// <summary>Inserts file Markdown at the cursor, or appends it on new lines when text is selected.</summary>
    private void InsertFiles(TextBox box, int row, int column, IReadOnlyList<string> files)
    {
        if (files.Count == 0 || !Still(box, row, column))
            return;

        var text = box.Text ?? string.Empty;
        var added = string.Join("\n", files);
        var at = Math.Max(box.SelectionStart, box.SelectionEnd);
        if (box.SelectionStart != box.SelectionEnd || !box.IsFocused)
        {
            at = text.Length;
            added = text.Length > 0 ? "\n" + added : added;
        }

        Replace(box, Math.Min(at, text.Length), Math.Min(at, text.Length), added);
    }

    private async Task AddLinkAsync()
    {
        if (Inserts is null || _table is null)
            return;

        var (row, column) = _cell;
        var box = _boxes[row, column];
        var length = box.Text?.Length ?? 0;
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, length);
        var selected = (box.Text ?? string.Empty)[start..end];

        // What is already a link or a picture isn't turned into the words of another: the new one goes after it.
        if (selected.AsSpan().ContainsAny('[', '\n'))
        {
            start = end;
            selected = string.Empty;
        }

        var link = await Inserts.ChooseLink(selected);
        if (!Still(box, row, column))
            return;

        Go(row, column, end);
        if (link is not null)
            Replace(box, start, end, link);
    }

    /// <summary>Puts text over part of a cell, as one step to undo.</summary>
    private void Replace(TextBox box, int start, int end, string with)
    {
        var text = box.Text ?? string.Empty;
        _typing = null;
        box.Text = text[..start] + with + text[end..];
        _typing = null;
        box.CaretIndex = start + with.Length;
        box.ClearSelection();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var paths = ProjectView.DraggedFilePaths(e);
        if (paths.Count == 0)
            return;

        e.DragEffects = Inserts is not null && _table is not null && paths.Any(File.Exists) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Files go into the cell they were dropped on, or the last cell used if dropped elsewhere on the grid.</summary>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = ProjectView.DraggedFilePaths(e);
        if (paths.Count == 0)
            return;

        e.Handled = true;
        e.DragEffects = DragDropEffects.None;
        if (Inserts is null || _table is null)
            return;

        var under = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<TextBox>().FirstOrDefault(x => x.Tag is ValueTuple<int, int>);
        var (row, column) = under?.Tag is ValueTuple<int, int> cell ? cell : _cell;
        var files = Inserts.AddDroppedFiles(paths);
        if (files.Count == 0)
            return;

        Go(row, column);
        InsertFiles(_boxes[row, column], row, column, files);
        e.DragEffects = DragDropEffects.Copy;
    }

    /// <summary>Shows a small copy of each picture a cell holds, at the side of its box.</summary>
    private void ShowPictures(TextBox box)
    {
        var files = Inserts?.PictureFiles(box.Text ?? string.Empty) ?? [];
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 6, 4), VerticalAlignment = VerticalAlignment.Top };
        foreach (var file in files.Take(3))
        {
            if (Thumbnail(file) is not { } bitmap)
                continue;

            var image = new Image { Source = bitmap, MaxWidth = 56, MaxHeight = 42 };
            ToolTip.SetTip(image, new Image { Source = bitmap, MaxWidth = 260, MaxHeight = 260 });
            panel.Children.Add(image);
        }

        box.InnerRightContent = panel.Children.Count > 0 ? panel : null;
    }

    private Bitmap? Thumbnail(string file)
    {
        if (_thumbnails.TryGetValue(file, out var known))
            return known;

        Bitmap? bitmap = null;
        try
        {
            using var stream = File.OpenRead(file);
            bitmap = Bitmap.DecodeToWidth(stream, 260);
        }
        catch (Exception)
        {
            // Not a picture after all, or one that can't be read: the cell shows its text and no more.
        }

        return _thumbnails[file] = bitmap;
    }

    // ----- Keys and pasting. -----

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_table is null)
            return;

        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (command && e.Key == Key.Z && !shift)
            Step(_undo, _redo);
        else if (command && (e.Key == Key.Y || (e.Key == Key.Z && shift)))
            Step(_redo, _undo);
        else if (command && e.Key == Key.K)
            _ = AddLinkAsync();
        else if (command && e.Key == Key.Enter)
            Close(keep: true);
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && _picked != Picked.Nothing)
            ClearPicked();
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            Cancel();
        else if (e.Source is not TextBox { Tag: ValueTuple<int, int> cell } box || !OnCellKey(e, box, cell.Item1, cell.Item2))
            return;

        e.Handled = true;
    }

    private bool OnCellKey(KeyEventArgs e, TextBox box, int row, int column)
    {
        var table = _table!;
        var shift = e.KeyModifiers == KeyModifiers.Shift;
        if (e.KeyModifiers != KeyModifiers.None && !shift)
            return false;

        var length = box.Text?.Length ?? 0;
        var plainCaret = !shift && box.SelectionStart == box.SelectionEnd;

        // Everything in the cell is selected on arriving in it, and then up and down carry straight on.
        var arrived = length > 0 && Math.Abs(box.SelectionEnd - box.SelectionStart) == length;
        switch (e.Key)
        {
            case Key.Tab:
                // From one cell to the next, along the row and then to the next one. Past the last cell is a new row.
                var next = row * table.ColumnCount + column + (shift ? -1 : 1);
                if (next >= table.RowCount * table.ColumnCount)
                    Change(t => t.InsertRow(t.RowCount), table.RowCount, 0);
                else if (next >= 0)
                    Go(next / table.ColumnCount, next % table.ColumnCount);

                return true;

            case Key.Enter when shift:
                box.SelectedText = "\n";
                return true;

            case Key.Enter:
                if (row + 1 < table.RowCount)
                    Go(row + 1, column);
                else
                    Change(t => t.InsertRow(t.RowCount), row + 1, column);

                return true;

            case Key.Up when !shift && row > 0 && (arrived || OnEdgeLine(box, last: false)):
                Go(row - 1, column);
                return true;

            case Key.Down when !shift && row + 1 < table.RowCount && (arrived || OnEdgeLine(box, last: true)):
                Go(row + 1, column);
                return true;

            case Key.Left when plainCaret && box.CaretIndex == 0 && column > 0:
                Go(row, column - 1, int.MaxValue);
                return true;

            case Key.Right when plainCaret && box.CaretIndex == length && column + 1 < table.ColumnCount:
                Go(row, column + 1, 0);
                return true;

            default:
                return false;
        }
    }

    /// <summary>Whether the cursor is on the first or last line of the box as it is drawn, so an arrow can't move it any further.</summary>
    private static bool OnEdgeLine(TextBox box, bool last)
    {
        if (box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { TextLayout: { } layout })
            return true;

        var line = layout.GetLineIndexFromCharacterIndex(box.CaretIndex, false);
        return line == (last ? layout.TextLines.Count - 1 : 0);
    }

    /// <summary>A block of cells copied from a spreadsheet fills as many cells from this one; other text goes in the box.</summary>
    private async Task PasteAsync(TextBox box, int row, int column)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        var text = await clipboard.TryGetTextAsync();
        if (_table is null)
            return;

        // With no text there may be a picture. Text wins when there is both, as in the note itself.
        if (string.IsNullOrEmpty(text))
        {
            if (Inserts is not null)
                InsertFiles(box, row, column, await Inserts.ClipboardPictures());

            return;
        }

        var cells = MarkdownTable.ParseCopiedCells(text);
        if (cells is null)
            box.SelectedText = text.ReplaceLineEndings("\n");
        else if (cells is [[var only]])
            box.SelectedText = only;
        else
            Change(t => t.Paste(row, column, cells), row, column);
    }
}
