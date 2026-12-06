using System.Net;
using System.Text;
using ClosedXML.Excel;

namespace Jot.Plugins.Excel;

/// <summary>
/// Turns a workbook into a web page for looking at, never for changing. Each cell comes out as the text Excel would
/// show for it, so currency, percentages and dates look as they do there. Colours, charts and pictures are not carried
/// over. The page is plain HTML and CSS: Jot shows it with scripts off, so the sheets are switched with links to
/// <c>#s2</c> and the CSS <c>:target</c> rule.
/// </summary>
internal static class WorkbookPage
{
    /// <summary>The most rows shown for a sheet. A bigger sheet is cut here and says so.</summary>
    public const int MaxRows = 5000;

    /// <summary>The most columns shown for a sheet.</summary>
    public const int MaxColumns = 100;

    /// <summary>
    /// The most bytes of page written across the workbook. Jot refuses a page over 16 MB, so this leaves room for the
    /// page around the tables. A sheet that fills 5,000 by 100 cells with short values is well inside it.
    /// </summary>
    private const long Budget = 14_000_000;

    /// <summary>The bytes the markup round a cell takes, <c>&lt;td&gt;&lt;/td&gt;</c>, counted without writing it out.</summary>
    private const int CellMarkup = 9;

    /// <summary>What has been written so far, for all the sheets of the workbook.</summary>
    private sealed class Written
    {
        public long Bytes;
    }

    /// <summary>Excel's default column is 8.43 characters wide, which is 64 pixels. Roughly 7 pixels a character plus padding.</summary>
    private const double PixelsPerCharacter = 7;

    /// <summary>What a character takes in the page's font, which is wider than Excel's default.</summary>
    private const double PixelsPerShownCharacter = 9;

    private const int RowHeaderWidth = 46;

    private const string ValuesOnly = "Values only: no colours, charts or pictures.";

    /// <summary>The page for a workbook, or a page saying why there is none (a damaged file, one with a password).</summary>
    public static string Render(byte[] content, string fileName, Action<string>? warn = null)
    {
        try
        {
            using var workbook = new XLWorkbook(new MemoryStream(content));
            var sheets = workbook.Worksheets.Where(x => x.Visibility == XLWorksheetVisibility.Visible).ToList();
            return sheets.Count == 0
                ? Notice(fileName, "This workbook has no visible sheets.")
                : Workbook(fileName, sheets);
        }
        catch (Exception ex)
        {
            // A damaged file, one protected by a password, or one in a form the reader doesn't know: they fail in many ways.
            warn?.Invoke($"Couldn't read \"{fileName}\": {ex.GetType().Name}: {ex.Message}");
            return Notice(fileName, "Excel couldn't open this workbook. It may be damaged or protected by a password.");
        }
    }

    private static string Workbook(string fileName, List<IXLWorksheet> sheets)
    {
        var body = new StringBuilder();
        var written = new Written();
        var rules = new StringBuilder();
        var tabs = new StringBuilder();
        var many = sheets.Count > 1;

        for (var i = 0; i < sheets.Count; i++)
        {
            var id = "s" + (i + 1);
            if (many)
            {
                tabs.Append($"<a href=\"#{id}\">{Encode(sheets[i].Name)}</a>");

                // The tab of the sheet on show is lit: the first until another is chosen.
                rules.Append(i == 0
                    ? $"body:not(:has(section:target)) nav a[href=\"#{id}\"],"
                    : string.Empty);
                rules.Append($"body:has(#{id}:target) nav a[href=\"#{id}\"],");
            }

            body.Append($"<section id=\"{id}\">");
            Sheet(body, sheets[i], written);
            body.Append("</section>\n");
        }

        var page = new StringBuilder(body.Length + 4096);
        page.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>")
            .Append(Encode(fileName)).Append("</title>\n<style>")
            .Append(Style(many ? 41 : 0));
        if (many)
            page.Append('\n').Append(rules.ToString().TrimEnd(',')).Append("{background:#fff;color:#0f6cbd;font-weight:600;box-shadow:0 1px 3px rgba(0,0,0,.25)}");
        page.Append("</style></head><body>\n");
        if (many)
            page.Append("<nav>").Append(tabs).Append("</nav>\n");
        page.Append(body).Append("</body></html>\n");
        return page.ToString();
    }

    private static void Sheet(StringBuilder html, IXLWorksheet sheet, Written written)
    {
        var last = sheet.LastCellUsed(XLCellsUsedOptions.Contents);
        if (last is null)
        {
            html.Append("<p class=\"note\">This sheet is empty. ").Append(ValuesOnly).Append("</p>");
            return;
        }

        var lastRow = last.Address.RowNumber;
        var lastColumn = last.Address.ColumnNumber;
        var rowCount = Math.Min(lastRow, MaxRows);
        var columnCount = Math.Min(lastColumn, MaxColumns);
        var cut = lastRow > MaxRows || lastColumn > MaxColumns;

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

        var visible = new List<int>();
        var widths = new double[columnCount];
        var right = new bool[columnCount];
        for (var c = 0; c < columnCount; c++)
        {
            var column = sheet.Column(c + 1);
            if (column.IsHidden)
                continue;

            // The workbook's width, widened where what is in the column would otherwise be cut off: Excel's default
            // width is sized for its own font, and a cell is better read in full than matched to the pixel.
            var fits = longest[c] * PixelsPerShownCharacter + 24;
            widths[c] = Math.Clamp(Math.Max(column.Width * PixelsPerCharacter + 12, fits), 56, 420);
            // A header is text over numbers, so a tie counts as numbers.
            right[c] = numeric[c] > 0 && numeric[c] >= text[c];
            visible.Add(c);
        }

        var tooBig = false;
        var start = html.Length;
        var shownRows = 0;

        html.Append("<table style=\"width:").Append((int)(RowHeaderWidth + visible.Sum(c => widths[c]))).Append("px\"><colgroup><col style=\"width:")
            .Append(RowHeaderWidth).Append("px\">");
        foreach (var c in visible)
            html.Append("<col style=\"width:").Append((int)widths[c]).Append("px\">");
        html.Append("</colgroup><thead><tr><th></th>");
        foreach (var c in visible)
            html.Append("<th>").Append(ColumnLetters(c)).Append("</th>");
        html.Append("</tr></thead><tbody>");

        foreach (var r in rowNumbers)
        {
            // Jot refuses a page over 16 MB, so a sheet that would take more stops here and says so.
            if (written.Bytes > Budget)
            {
                tooBig = true;
                break;
            }

            var line = rows[r];
            html.Append("<tr><th>").Append(r).Append("</th>");
            written.Bytes += 24;
            foreach (var c in visible)
            {
                html.Append(right[c] ? "<td class=\"r\">" : "<td>");
                written.Bytes += CellMarkup + (right[c] ? 10 : 0);
                if (line[c].Length > 0)
                {
                    var encoded = Encode(line[c]);
                    html.Append(encoded);
                    written.Bytes += Encoding.UTF8.GetByteCount(encoded);
                }

                html.Append("</td>");
            }

            html.Append("</tr>");
            shownRows++;
        }

        html.Append("</tbody></table>");

        // The note goes above the table, where it is seen without scrolling to the end of a long sheet.
        var note = tooBig
            ? $"The first {shownRows:N0} rows only: the sheet is too big to show in full. {ValuesOnly}"
            : cut
                ? $"First {MaxRows:N0} rows and {MaxColumns} columns only. {ValuesOnly}"
                : ValuesOnly;
        html.Insert(start, $"<p class=\"note\">{Encode(note)}</p>");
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

    /// <summary>A, B, … Z, AA, AB, … for a column counted from 0.</summary>
    private static string ColumnLetters(int index)
    {
        var letters = string.Empty;
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
            letters = (char)('A' + (n - 1) % 26) + letters;

        return letters;
    }

    private static string Notice(string fileName, string message) =>
        $"<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>{Encode(fileName)}</title>\n<style>{Style(0)}</style></head><body><p class=\"notice\">{Encode(message)}</p></body></html>\n";

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    /// <summary>The page's look. White behind it, as Jot shows pages; <paramref name="tabsHeight"/> keeps the column letters below the tabs.</summary>
    private static string Style(int tabsHeight) => $$"""
        html{background:#fff}
        body{margin:0;font:13px "Segoe UI",system-ui,sans-serif;color:#1f1f1f;background:#fff}
        nav{position:sticky;top:0;z-index:3;box-sizing:border-box;height:{{tabsHeight}}px;display:flex;gap:4px;align-items:center;padding:0 10px;background:#f3f3f3;border-bottom:1px solid #d0d0d0;overflow-x:auto}
        nav a{padding:4px 12px;border-radius:4px;color:#333;text-decoration:none;white-space:nowrap}
        nav a:hover{background:#e4e4e4}
        section{display:none}
        section:target,body:not(:has(section:target)) section:first-of-type{display:block}
        .note,.notice{margin:0;padding:8px 12px;color:#666;font-size:12px}
        .notice{padding:24px;font-size:14px;color:#1f1f1f}
        table{border-collapse:separate;border-spacing:0;table-layout:fixed}
        th,td{height:27px;box-sizing:border-box;padding:0 8px;border-right:1px solid #e0e0e0;border-bottom:1px solid #e0e0e0;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
        th{background:#f3f3f3;color:#555;font-weight:400;text-align:center}
        thead th{position:sticky;top:{{tabsHeight}}px;z-index:2}
        tbody th{position:sticky;left:0;z-index:1}
        thead th:first-child{left:0;z-index:3}
        td.r{text-align:right}
        """;
}
