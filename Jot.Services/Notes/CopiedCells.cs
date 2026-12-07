namespace Jot.Services.Notes;

/// <summary>Tells cells copied from a spreadsheet from other text, so that pasting them into a note can make a table.</summary>
public static class CopiedCells
{
    /// <summary>The clipboard formats Excel, and programs that copy as it does, offer beside the text.</summary>
    private static readonly string[] SpreadsheetFormats = ["Biff12", "Biff8", "Biff5", "XML Spreadsheet"];

    public static bool IsSpreadsheetFormat(string format) => SpreadsheetFormats.Contains(format, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The cells in copied text, row by row, or null when it should be pasted as it is.
    /// </summary>
    /// <param name="fromSpreadsheet">
    /// The clipboard says a spreadsheet put it there. Without that, only an even block of tab-separated text is taken for
    /// cells (as from Google Sheets), so that tab-indented code stays code.
    /// </param>
    /// <returns>Every row the same length, with the empty rows and columns at the end left off. A single cell is one row of one.</returns>
    public static List<List<string>>? Read(string text, bool fromSpreadsheet)
    {
        if (MarkdownTable.ParseCopiedCells(text) is not { } rows)
            return null;

        if (!fromSpreadsheet && (rows.Count < 2 || rows[0].Count < 2 || rows.Any(x => x.Count != rows[0].Count)
                                 || rows.All(x => x[0].Trim().Length == 0)))
            return null;

        // A whole column or row selected in a spreadsheet brings all the empty cells after the last one used.
        while (rows.Count > 1 && rows[^1].All(x => x.Trim().Length == 0))
            rows.RemoveAt(rows.Count - 1);

        var width = Math.Max(1, rows.Max(row => row.FindLastIndex(x => x.Trim().Length > 0) + 1));
        return rows
            .Select(row => Enumerable.Range(0, width).Select(i => i < row.Count ? row[i] : string.Empty).ToList())
            .ToList();
    }
}
