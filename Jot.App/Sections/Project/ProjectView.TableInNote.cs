using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Editing a table where it stands in the formatted view. Until it is clicked it is drawn like the rest of the note, so its
/// links, pictures and bold text look and work as they should. A click on a cell puts the grid in its place, and a click
/// anywhere else, or Escape, puts the drawn table back. The note changes along with the grid, and is saved like anything typed.
/// </summary>
public partial class ProjectView
{
    /// <summary>The table being edited, and where in the note it is.</summary>
    private sealed class TableInPlace
    {
        public required ProjectViewModel ViewModel { get; init; }
        public required TableEditorView Editor { get; init; }

        /// <summary>The table as it was drawn, which the grid stands in for.</summary>
        public required Control Drawn { get; init; }

        /// <summary>Which of the note's tables it is.</summary>
        public required int Index { get; init; }

        /// <summary>Where on the page the click that opened it was.</summary>
        public required Point ClickedAt { get; init; }

        public required int FirstLine { get; set; }

        /// <summary>How far the note was scrolled to keep the cell under the mouse, which is taken back at the end.</summary>
        public Vector ScrolledBy { get; set; }

        /// <summary>The table's lines as they now are in the note.</summary>
        public required List<string> Lines { get; set; }

        /// <summary>The lines as they were found, however they were spaced, and as Jot writes the same table.</summary>
        public required List<string> AsFound { get; init; }

        public required List<string> Unchanged { get; init; }
    }

    private TableInPlace? _tableInNote;

    /// <summary>The cell the mouse went down on, while it is down, and where that was.</summary>
    private (int Table, int Row, int Column)? _pressedCell;

    private Point _pressedAt;
    private bool _pressedOutsideTable;

    /// <summary>The click under way was on a link, which is followed rather than the cell it is in being edited.</summary>
    private bool _linkFollowed;

    private void SetUpTablesInNote()
    {
        AddHandler(PointerPressedEvent, OnPressForTable, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnReleaseForTable, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private RelayCommand<string> FollowLinks(ProjectViewModel viewModel) => new(link =>
    {
        _linkFollowed = true;
        viewModel.OpenLinkCommand.Execute(link);
    });

    private void OnPressForTable(object? sender, PointerPressedEventArgs e)
    {
        _pressedCell = null;
        _pressedOutsideTable = false;
        _linkFollowed = false;

        // A press in a menu also comes by here, though the menu isn't part of the page.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source || !this.IsVisualAncestorOf(source))
            return;

        // The second press of a double click on the drawn table, which the first has opened. The cells may have moved down a
        // little, so it isn't left to the one now under the mouse: it selects what is in the cell that was clicked.
        var at = e.GetPosition(this);
        if (e.ClickCount > 1 && _tableInNote is { } opened && Near(at, opened.ClickedAt))
        {
            opened.Editor.SelectCell();
            e.Handled = true;
            return;
        }

        _pressedAt = at;
        _pressedOutsideTable = _tableInNote is { } open && !IsIn(open.Editor, source) && !IsIn(LinkPicker, source);
        if (e.ClickCount == 1 && e.KeyModifiers == KeyModifiers.None && _viewModel is { IsRenderedView: true, IsMarkdownDocument: true }
            && IsIn(NoteViewer, source))
            _pressedCell = TableAt(source);
    }

    private static bool Near(Point a, Point b) => Math.Abs(a.X - b.X) <= 4 && Math.Abs(a.Y - b.Y) <= 4;

    private static bool IsIn(Visual container, Visual x) => container == x || container.IsVisualAncestorOf(x);

    /// <summary>Done as the mouse comes up, since a press may be the start of selecting text. What is selected then stays so.</summary>
    private void OnReleaseForTable(object? sender, PointerReleasedEventArgs e)
    {
        var (cell, outside, at) = (_pressedCell, _pressedOutsideTable, _pressedAt);
        _pressedCell = null;
        _pressedOutsideTable = false;
        if ((cell is null && !outside) || !Near(e.GetPosition(this), at))
            return;

        // Posted, so that whatever was clicked has its click before the page changes.
        var (viewModel, path) = (_viewModel, _viewModel?.DocumentPath);
        Dispatcher.UIThread.Post(() =>
        {
            CloseTableInNote();

            // After the note has been drawn again with the changes to the table just closed.
            if (!_linkFollowed && cell is var (table, row, column))
                Dispatcher.UIThread.Post(() =>
                {
                    if (_viewModel == viewModel && viewModel?.DocumentPath == path)
                        OpenTableInNote(table, row, column, at);
                }, DispatcherPriority.Background);
        }, DispatcherPriority.Input);
    }

    private static List<string> LinesOf(ProjectViewModel viewModel) => [.. viewModel.DocumentText.ReplaceLineEndings("\n").Split('\n')];

    private void OpenTableInNote(int index, int row, int column, Point clickedAt)
    {
        if (_tableInNote is not null || _viewModel is not { IsRenderedView: true, IsMarkdownDocument: true } viewModel)
            return;

        var lines = LinesOf(viewModel);
        var drawn = NoteViewer.GetVisualDescendants().OfType<Border>().FirstOrDefault(x => x.Classes.Contains("Table") && TableAt(x)?.Table == index);
        if (drawn?.Parent is not Panel panel || MarkdownTable.FindAll(lines).ElementAtOrDefault(index) is not { } found)
            return;

        ClearNoteSelection();
        var cell = drawn.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(x => x.Parent is Grid grid && grid.Classes.Contains("Table") && Grid.GetRow(x) == row && Grid.GetColumn(x) == column);
        var wasAt = cell?.TranslatePoint(default, NoteViewer);

        var editor = new TableEditorView { Inserts = this, Exporter = TableEditor.Exporter };
        editor.ShowInline(drawn.Bounds.Width);
        var written = lines.GetRange(found.FirstLine, found.LineCount);
        var open = _tableInNote = new TableInPlace
        {
            ViewModel = viewModel,
            Editor = editor,
            Drawn = drawn,
            Index = index,
            ClickedAt = clickedAt,
            FirstLine = found.FirstLine,
            Lines = written,
            AsFound = written,
            Unchanged = [.. found.Table.Write()]
        };
        viewModel.HoldDrawing = true;

        editor.Changed += table => WriteTableInNote(open, table);
        editor.Closed += _ => CloseTableInNote(hadFocus: true);

        // The note was drawn again for some other reason, or the tab was left.
        editor.DetachedFromVisualTree += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_tableInNote == open)
                CloseTableInNote();
        });

        PutInPlaceOf(panel, drawn, editor);
        editor.Open(found.Table, row, column, int.MaxValue);

        // The letters over the columns push the cells down: scrolled by as much, the cell stays under the mouse.
        NoteViewer.UpdateLayout();
        if (wasAt is { } before && editor.CellBox(row, column)?.TranslatePoint(default, NoteViewer) is { } now)
        {
            var scrolled = NoteViewer.ScrollValue;
            NoteViewer.ScrollValue += new Vector(0, now.Y - before.Y);
            open.ScrolledBy = NoteViewer.ScrollValue - scrolled;
        }
    }

    /// <summary>Puts the drawn table back. If the table was changed the note is then drawn again.</summary>
    /// <param name="hadFocus">The grid has closed itself, and its cells, which were being typed in, have already gone.</param>
    private void CloseTableInNote(bool hadFocus = false)
    {
        if (_tableInNote is not { } open)
            return;

        _tableInNote = null;
        hadFocus |= open.Editor.IsKeyboardFocusWithin;
        if (open.Editor.Parent is Panel panel)
            PutInPlaceOf(panel, open.Editor, open.Drawn);

        open.Editor.Dismiss();
        if (open.ScrolledBy != default)
            NoteViewer.ScrollValue -= open.ScrolledBy;

        open.ViewModel.HoldDrawing = false;
        if (hadFocus)
            FocusNote();
    }

    /// <summary>
    /// Gives the keyboard to the formatted note, so the page's shortcuts go on working when what had it is gone. The note
    /// only takes it this once: clicking in it doesn't otherwise move it from the file list.
    /// </summary>
    private void FocusNote()
    {
        void OnLost(object? sender, FocusChangedEventArgs e)
        {
            NoteViewer.LostFocus -= OnLost;
            NoteViewer.Focusable = false;
        }

        NoteViewer.Focusable = true;
        if (NoteViewer.Focus())
            NoteViewer.LostFocus += OnLost;
    }

    /// <summary>The table's first line in the note, or -1 if the table is no longer there as it was last written.</summary>
    private static int FindTableInNote(TableInPlace open, List<string> lines)
    {
        bool IsAt(int line) => line + open.Lines.Count <= lines.Count && lines.GetRange(line, open.Lines.Count).SequenceEqual(open.Lines);

        if (IsAt(open.FirstLine))
            return open.FirstLine;

        // Something above it changed, such as a checklist.
        return MarkdownTable.FindAll(lines).ElementAtOrDefault(open.Index) is { } found && IsAt(found.FirstLine) ? found.FirstLine : -1;
    }

    private void WriteTableInNote(TableInPlace open, MarkdownTable table)
    {
        if (_tableInNote != open || _viewModel != open.ViewModel)
            return;

        var lines = LinesOf(open.ViewModel);
        var at = FindTableInNote(open, lines);
        if (at < 0)
        {
            CloseTableInNote();
            return;
        }

        // Back to how it was opened: the note's own text, however it was spaced.
        List<string> written = [.. table.Write()];
        if (written.SequenceEqual(open.Unchanged))
            written = open.AsFound;

        lines.RemoveRange(at, open.Lines.Count);
        lines.InsertRange(at, written);
        open.FirstLine = at;
        open.Lines = written;
        open.ViewModel.SetTextFromPreview(string.Join(open.ViewModel.DocumentText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n", lines));
    }

    /// <summary>The grid goes with the note it is in, with the formatted view, and when the table is changed from elsewhere.</summary>
    private void KeepTableInNote(string? changed)
    {
        if (_tableInNote is not { } open)
            return;

        if ((changed == nameof(ProjectViewModel.DocumentPath) && !open.ViewModel.IsFollowingRename)
            || (changed == nameof(ProjectViewModel.IsRenderedView) && !open.ViewModel.IsRenderedView))
        {
            CloseTableInNote();
        }
        else if (changed == nameof(ProjectViewModel.DocumentText) && FindTableInNote(open, LinesOf(open.ViewModel)) < 0)
        {
            CloseTableInNote();
            open.ViewModel.ShowToast("The table was changed elsewhere while it was being edited here. The note is as it now is.");
        }
    }
}
