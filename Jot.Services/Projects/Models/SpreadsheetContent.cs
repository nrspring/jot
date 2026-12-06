namespace Jot.Services.Projects.Models;

/// <summary>
/// One sheet of a workbook as it is shown: each cell as the text Excel would display, in a grid starting at A1.
/// Hidden rows are left out; hidden columns are kept but marked so they can be hidden.
/// </summary>
/// <param name="Name">The sheet's tab name.</param>
/// <param name="Rows">The rows to show, each as one text per column. Empty text is an empty cell.</param>
/// <param name="RowNumbers">The row number in the workbook of each entry in <paramref name="Rows"/>.</param>
/// <param name="ColumnCount">How many columns are shown.</param>
/// <param name="ColumnWidths">Each column's width in pixels, from the workbook.</param>
/// <param name="HiddenColumns">Which columns are hidden in the workbook.</param>
/// <param name="RightAligned">Which columns hold mostly numbers or dates, which Excel lines up on the right.</param>
/// <param name="Truncated">True when the sheet is bigger than what is shown.</param>
public record SheetData(
    string Name,
    IReadOnlyList<string[]> Rows,
    IReadOnlyList<int> RowNumbers,
    int ColumnCount,
    IReadOnlyList<double> ColumnWidths,
    IReadOnlyList<bool> HiddenColumns,
    IReadOnlyList<bool> RightAligned,
    bool Truncated);

/// <summary>The visible sheets of a workbook, or why it couldn't be read.</summary>
public record SpreadsheetContent(IReadOnlyList<SheetData> Sheets, string? Error = null);
