using ClosedXML.Excel;
using Jot.Services.Projects.Models;

namespace Jot.Services.Projects.Implementations;

/// <summary>
/// Reads a workbook for looking at, never for changing. Each cell comes out as the text Excel would show for it, so
/// currency, percentages and dates look as they do there. Formatting, charts and pictures are not carried over.
/// </summary>
public static class SpreadsheetReader
{
    /// <summary>The most rows shown for a sheet. A bigger sheet is cut here and says so.</summary>
    public const int MaxRows = 5000;

    /// <summary>The most columns shown for a sheet.</summary>
    public const int MaxColumns = 100;

    /// <summary>Excel's default column is 8.43 characters wide, which is 64 pixels. Roughly 7 pixels a character plus padding.</summary>
    private const double PixelsPerCharacter = 7;

    /// <summary>What a character takes in the grid's font, which is wider than Excel's default.</summary>
    private const double PixelsPerShownCharacter = 9;

    public static SpreadsheetContent Read(Stream stream)
    {
        try
        {
            using var workbook = new XLWorkbook(stream);

            var sheets = new List<SheetData>();
            foreach (var sheet in workbook.Worksheets)
            {
                if (sheet.Visibility == XLWorksheetVisibility.Visible)
                    sheets.Add(ReadSheet(sheet));
            }

            return sheets.Count == 0
                ? new SpreadsheetContent([], "This workbook has no visible sheets.")
                : new SpreadsheetContent(sheets);
        }
        catch (Exception)
        {
            // A damaged file, one protected by a password, or one in a form the reader doesn't know: they fail in many ways.
            return new SpreadsheetContent([], "Jot couldn't open this workbook. It may be damaged or protected by a password.");
        }
    }

    private static SheetData ReadSheet(IXLWorksheet sheet)
    {
        var last = sheet.LastCellUsed(XLCellsUsedOptions.Contents);
        if (last is null)
            return new SheetData(sheet.Name, [], [], 0, [], [], [], false);

        var lastRow = last.Address.RowNumber;
        var lastColumn = last.Address.ColumnNumber;
        var rowCount = Math.Min(lastRow, MaxRows);
        var columnCount = Math.Min(lastColumn, MaxColumns);
        var truncated = lastRow > MaxRows || lastColumn > MaxColumns;

        // One entry for every visible row, empty rows included, so the row numbers down the side match the workbook's.
        var hiddenRows = sheet.Rows(1, rowCount).Where(x => x.IsHidden).Select(x => x.RowNumber()).ToHashSet();
        var rows = new Dictionary<int, string[]>();
        var rowNumbers = new List<int>();
        for (var r = 1; r <= rowCount; r++)
        {
            if (hiddenRows.Contains(r))
                continue;

            var cells = new string[columnCount];
            Array.Fill(cells, string.Empty);
            rows[r] = cells;
            rowNumbers.Add(r);
        }

        var longest = new int[columnCount];
        var numeric = new int[columnCount];
        var text = new int[columnCount];
        foreach (var cell in sheet.CellsUsed(XLCellsUsedOptions.Contents))
        {
            var r = cell.Address.RowNumber;
            var c = cell.Address.ColumnNumber;
            if (r > rowCount || c > columnCount || !rows.TryGetValue(r, out var line))
                continue;

            var shown = TextOf(cell);
            if (shown.Length == 0)
                continue;

            line[c - 1] = shown;
            longest[c - 1] = Math.Max(longest[c - 1], shown.Length);
            if (cell.DataType is XLDataType.Number or XLDataType.DateTime or XLDataType.TimeSpan)
                numeric[c - 1]++;
            else
                text[c - 1]++;
        }

        var widths = new double[columnCount];
        var hidden = new bool[columnCount];
        var right = new bool[columnCount];
        for (var c = 0; c < columnCount; c++)
        {
            var column = sheet.Column(c + 1);
            // The workbook's width, widened where what is in the column would otherwise be cut off: Excel's default
            // width is sized for its own font, and a cell is better read in full than matched to the pixel.
            var fits = longest[c] * PixelsPerShownCharacter + 24;
            widths[c] = Math.Clamp(Math.Max(column.Width * PixelsPerCharacter + 12, fits), 56, 420);
            hidden[c] = column.IsHidden;
            // A header is text over numbers, so a tie counts as numbers.
            right[c] = numeric[c] > 0 && numeric[c] >= text[c];
        }

        return new SheetData(sheet.Name, rowNumbers.Select(x => rows[x]).ToList(), rowNumbers, columnCount, widths, hidden, right, truncated);
    }

    /// <summary>What Excel would show in the cell. A formula shows the result Excel saved with the file.</summary>
    private static string TextOf(IXLCell cell)
    {
        try
        {
            return cell.GetFormattedString();
        }
        catch (Exception)
        {
            try
            {
                return cell.CachedValue.ToString() ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }
}
