using Avalonia.Controls;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// A file that is a table of cells (a .csv file) edited in the grid that notes' tables use. The grid changes the table, and
/// each change is given to the plugin, which writes the cells as the file's text; that is saved like anything typed. Cancel
/// puts the text back as it was when the grid opened.
/// </summary>
public partial class ProjectView
{
    /// <summary>True while the grid is changing a file's table rather than a table in a note.</summary>
    private bool _fileTableOpen;

    private string _fileTableAsOpened = string.Empty;
    private ICellInserts? _insertsBeforeFileTable;

    private async void OnTableEditRequested(object? sender, EventArgs e) => await OpenFileTableAsync(1, 0);

    /// <param name="row">The row to start in. Row 0 is the headings.</param>
    private async Task OpenFileTableAsync(int row, int column)
    {
        if (_viewModel is not { ShowsTable: true } viewModel || TableEditor.IsOpen)
            return;

        var path = viewModel.DocumentPath;
        var rows = await viewModel.ReadTableRowsAsync();
        if (_viewModel != viewModel || viewModel.DocumentPath != path)
            return;

        if (rows is null)
        {
            viewModel.ShowToast("Jot couldn't read this file as a table. Choose Text to edit it as it is.");
            return;
        }

        if (rows.Count > ProjectViewModel.MaxTableRows)
        {
            viewModel.ShowToast($"This file has {rows.Count:N0} rows, too many for the grid. Choose Text to edit it as text.");
            return;
        }

        _fileTableOpen = true;
        viewModel.TableGridOpen = true;
        _fileTableAsOpened = viewModel.DocumentText;

        // Pictures and links are a note's, and mean nothing in a cell of a file.
        _insertsBeforeFileTable = TableEditor.Inserts;
        TableEditor.Inserts = null;
        TableEditor.ForFile = true;
        TableEditor.Open(MarkdownTable.FromCells(rows), Math.Min(row, rows.Count - 1), column);
    }

    /// <summary>The grid changed the file's table.</summary>
    private void OnFileTableChanged(MarkdownTable table)
    {
        var rows = Enumerable.Range(0, table.RowCount)
            .Select(r => (IReadOnlyList<string>)Enumerable.Range(0, table.ColumnCount).Select(c => table[r, c]).ToList())
            .ToList();
        _ = _viewModel?.ApplyTableAsync(rows);
    }

    /// <summary>The grid was taken away without being closed, because the file it was for has gone. What was typed in it is already in the file's text.</summary>
    private void EndFileTable()
    {
        if (!_fileTableOpen)
            return;

        _fileTableOpen = false;
        TableEditor.Inserts = _insertsBeforeFileTable;
        TableEditor.ForFile = false;
        if (_viewModel is not null)
            _viewModel.TableGridOpen = false;
    }

    private void OnFileTableClosed(bool keep)
    {
        _fileTableOpen = false;
        TableEditor.Inserts = _insertsBeforeFileTable;
        TableEditor.ForFile = false;
        if (_viewModel is not { } viewModel)
            return;

        viewModel.TableGridOpen = false;
        if (!keep)
            viewModel.RestoreText(_fileTableAsOpened);

        viewModel.RefreshTable();
    }
}
