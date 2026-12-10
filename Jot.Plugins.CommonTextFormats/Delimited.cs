using System.Text;

namespace Jot.Plugins.CommonTextFormats;

/// <summary>
/// Reads and writes comma, semicolon and tab separated files (RFC 4180: a cell with the separator, a quote or a line break in
/// it is in quotes, and a quote inside is doubled). Writing keeps the file's own separator and line endings.
/// </summary>
internal static class Delimited
{
    /// <summary>The separator a file uses: tab for .tsv, and for the rest whichever of comma, semicolon and tab is most common on its first line outside quotes (comma when there is a tie or none).</summary>
    public static char SeparatorOf(string extension, string text)
    {
        if (extension == ".tsv")
            return '\t';

        int comma = 0, semicolon = 0, tab = 0;
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"')
                quoted = !quoted;
            else if (!quoted && c is '\n' or '\r')
                break;
            else if (!quoted)
            {
                if (c == ',') comma++;
                else if (c == ';') semicolon++;
                else if (c == '\t') tab++;
            }
        }

        return semicolon > comma && semicolon >= tab ? ';' : tab > comma && tab > semicolon ? '\t' : ',';
    }

    /// <summary>The rows of cells in the text. A line break at the very end doesn't make an extra row; an empty text has no rows.</summary>
    public static List<List<string>> Read(string text, char separator)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var any = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                    quoted = false;
                else
                    cell.Append(c);

                continue;
            }

            if (c == '"' && cell.Length == 0)
            {
                quoted = true;
                any = true;
            }
            else if (c == separator)
            {
                row.Add(cell.ToString());
                cell.Clear();
                any = true;
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;

                row.Add(cell.ToString());
                cell.Clear();
                rows.Add(row);
                row = [];
                any = false;
            }
            else
            {
                cell.Append(c);
                any = true;
            }
        }

        if (any || cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The text for rows of cells, with the line endings of <paramref name="original"/> (the system's for a file with none) and a line break at the end if it had one, or had nothing.</summary>
    public static string Write(IReadOnlyList<IReadOnlyList<string>> rows, char separator, string original)
    {
        var newline = original.Contains("\r\n") ? "\r\n" : original.Contains('\n') ? "\n" : original.Contains('\r') ? "\r" : Environment.NewLine;
        var endsWithBreak = original.Length == 0 || original.EndsWith('\n') || original.EndsWith('\r');

        var text = new StringBuilder();
        for (var r = 0; r < rows.Count; r++)
        {
            if (r > 0)
                text.Append(newline);

            for (var c = 0; c < rows[r].Count; c++)
            {
                if (c > 0)
                    text.Append(separator);

                text.Append(Quote(rows[r][c], separator));
            }
        }

        if (endsWithBreak && rows.Count > 0)
            text.Append(newline);

        return text.ToString();
    }

    private static string Quote(string cell, char separator) =>
        cell.Length > 0 && (cell.Contains(separator) || cell.Contains('"') || cell.Contains('\n') || cell.Contains('\r') || char.IsWhiteSpace(cell[0]) || char.IsWhiteSpace(cell[^1]))
            ? "\"" + cell.Replace("\"", "\"\"") + "\""
            : cell;
}
