using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jot.Services.Notes;

public enum ColumnAlignment
{
    None,
    Left,
    Center,
    Right
}

/// <summary>A table found in a note, and which of the note's lines it is.</summary>
public sealed record TableInNote(MarkdownTable Table, int FirstLine, int LineCount);

/// <summary>
/// A Markdown table taken apart into cells, so it can be changed without touching the bars and dashes, and written out again.
/// A cell holds what would be typed in it: a bar is just a bar (it is escaped as "\|" in the file) and a new line is a new line
/// (a "&lt;br&gt;" in the file). Row 0 is the headings. There is always at least one column.
/// </summary>
public sealed partial class MarkdownTable
{
    /// <summary>A column isn't padded wider than this in the file: one long cell would put every row far off to the side.</summary>
    private const int WidestPadding = 40;

    private readonly List<List<string>> _rows;
    private readonly List<ColumnAlignment> _alignments;

    private MarkdownTable(string prefix, List<List<string>> rows, List<ColumnAlignment> alignments)
    {
        Prefix = prefix;
        _rows = rows;
        _alignments = alignments;
    }

    /// <summary>What every line of the table starts with: its indent, and the ">" marks of a quote it is in.</summary>
    public string Prefix { get; }

    /// <summary>How many rows, the headings included.</summary>
    public int RowCount => _rows.Count;

    public int ColumnCount => _alignments.Count;

    public string this[int row, int column]
    {
        get => _rows[row][column];
        set => _rows[row][column] = value.ReplaceLineEndings("\n");
    }

    public ColumnAlignment Alignment(int column) => _alignments[column];

    public void Align(int column, ColumnAlignment alignment) => _alignments[column] = alignment;

    public MarkdownTable Clone() => new(Prefix, _rows.Select(x => x.ToList()).ToList(), _alignments.ToList());

    /// <summary>
    /// A table of only these rows and columns, in the order they have here. The headings always come too, so what is in
    /// the cells can still be told apart. It stands on its own, outside any quote or indent.
    /// </summary>
    public MarkdownTable Part(IEnumerable<int> rows, IEnumerable<int> columns)
    {
        var across = columns.Where(c => c >= 0 && c < ColumnCount).Distinct().Order().ToList();
        var down = rows.Where(r => r > 0 && r < RowCount).Distinct().Order().Prepend(0);
        return new MarkdownTable(string.Empty,
            down.Select(r => across.Select(c => _rows[r][c]).ToList()).ToList(),
            across.Select(c => _alignments[c]).ToList());
    }

    /// <summary>
    /// A table of these cells, the first row being the headings. A column with nothing but numbers under its heading is
    /// lined up on the right, as a spreadsheet shows them.
    /// </summary>
    public static MarkdownTable FromCells(IReadOnlyList<IReadOnlyList<string>> cells)
    {
        var columns = Math.Max(1, cells.Max(x => x.Count));
        var rows = cells
            .Select(row => Enumerable.Range(0, columns).Select(i => i < row.Count ? row[i].ReplaceLineEndings("\n").Trim() : string.Empty).ToList())
            .ToList();

        var alignments = Enumerable.Range(0, columns).Select(column =>
        {
            var filled = rows.Skip(1).Select(x => x[column]).Where(x => x.Length > 0).ToList();
            return filled.Count > 0 && filled.All(x => TryNumber(x, out _)) ? ColumnAlignment.Right : ColumnAlignment.None;
        }).ToList();

        return new MarkdownTable(string.Empty, rows, alignments);
    }

    // ----- Rows and columns. The heading row stays where it is: only the rows under it are added, moved and taken away. -----

    /// <summary>Puts an empty row at <paramref name="index"/>, which is 1 or more.</summary>
    public void InsertRow(int index) => _rows.Insert(Math.Clamp(index, 1, RowCount), Enumerable.Repeat(string.Empty, ColumnCount).ToList());

    public void DeleteRow(int index)
    {
        if (index > 0 && index < RowCount)
            _rows.RemoveAt(index);
    }

    /// <summary>A copy of the row, put straight after it. A copy of the headings is the first row under them.</summary>
    public void DuplicateRow(int index) => _rows.Insert(index + 1, _rows[index].ToList());

    /// <summary>Moves a row up (<paramref name="by"/> -1) or down (1). False when it can't go that way.</summary>
    public bool MoveRow(int index, int by)
    {
        var to = index + by;
        if (index < 1 || index >= RowCount || to < 1 || to >= RowCount)
            return false;

        (_rows[index], _rows[to]) = (_rows[to], _rows[index]);
        return true;
    }

    public void InsertColumn(int index)
    {
        index = Math.Clamp(index, 0, ColumnCount);
        foreach (var row in _rows)
            row.Insert(index, string.Empty);

        _alignments.Insert(index, ColumnAlignment.None);
    }

    public void DeleteColumn(int index)
    {
        if (ColumnCount == 1 || index < 0 || index >= ColumnCount)
            return;

        foreach (var row in _rows)
            row.RemoveAt(index);

        _alignments.RemoveAt(index);
    }

    public void DuplicateColumn(int index)
    {
        foreach (var row in _rows)
            row.Insert(index + 1, row[index]);

        _alignments.Insert(index + 1, _alignments[index]);
    }

    public bool MoveColumn(int index, int by)
    {
        var to = index + by;
        if (index < 0 || index >= ColumnCount || to < 0 || to >= ColumnCount)
            return false;

        foreach (var row in _rows)
            (row[index], row[to]) = (row[to], row[index]);

        (_alignments[index], _alignments[to]) = (_alignments[to], _alignments[index]);
        return true;
    }

    /// <summary>
    /// Puts the rows in the order of a column: as numbers when everything in it is one, and as text otherwise. Rows with nothing
    /// in that column go last either way, and rows that are equal keep their order.
    /// </summary>
    public void Sort(int column, bool descending)
    {
        var body = _rows.Skip(1).ToList();
        var filled = body.Where(x => x[column].Trim().Length > 0).ToList();
        var empty = body.Where(x => x[column].Trim().Length == 0).ToList();

        var numbers = filled.All(x => TryNumber(x[column], out _));
        double Number(List<string> row) => TryNumber(row[column], out var value) ? value : 0;
        var text = StringComparer.CurrentCultureIgnoreCase;

        IEnumerable<List<string>> sorted = (numbers, descending) switch
        {
            (true, false) => filled.OrderBy(Number),
            (true, true) => filled.OrderByDescending(Number),
            (false, false) => filled.OrderBy(x => x[column].Trim(), text),
            (false, true) => filled.OrderByDescending(x => x[column].Trim(), text)
        };

        var result = sorted.Concat(empty).ToList();
        _rows.RemoveRange(1, _rows.Count - 1);
        _rows.AddRange(result);
    }

    private static bool TryNumber(string cell, out double value) =>
        double.TryParse(cell.Trim().TrimEnd('%'), NumberStyles.Any, CultureInfo.CurrentCulture, out value);

    /// <summary>Lays a block of cells over the table with its top left at (<paramref name="row"/>, <paramref name="column"/>), adding rows and columns for what doesn't fit.</summary>
    public void Paste(int row, int column, IReadOnlyList<IReadOnlyList<string>> block)
    {
        while (RowCount < row + block.Count)
            InsertRow(RowCount);

        var width = block.Count == 0 ? 0 : block.Max(x => x.Count);
        while (ColumnCount < column + width)
            InsertColumn(ColumnCount);

        for (var r = 0; r < block.Count; r++)
        {
            for (var c = 0; c < block[r].Count; c++)
                this[row + r, column + c] = block[r][c];
        }
    }

    /// <summary>
    /// The cells in text copied from a spreadsheet: columns split by tabs and rows by new lines, with a cell that has either in it
    /// put in quotes. Null when the text isn't like that, and so is only text.
    /// </summary>
    public static List<List<string>>? ParseCopiedCells(string text)
    {
        text = text.ReplaceLineEndings("\n");

        // A spreadsheet ends what it copies with a new line; typed text copied from somewhere usually doesn't.
        if (!text.Contains('\t') && !text.EndsWith('\n'))
            return null;

        if (text.EndsWith('\n'))
            text = text[..^1];

        var rows = new List<List<string>> { new() };
        var at = 0;
        while (true)
        {
            rows[^1].Add(ReadCopiedCell(text, ref at));
            if (at >= text.Length)
                return rows;

            if (text[at++] == '\n')
                rows.Add([]);
        }
    }

    /// <summary>One cell from <paramref name="at"/>, which is left on the tab or new line that ends it.</summary>
    private static string ReadCopiedCell(string text, ref int at)
    {
        if (at < text.Length && text[at] == '"')
        {
            var cell = new StringBuilder();
            for (var i = at + 1; i < text.Length; i++)
            {
                if (text[i] != '"')
                {
                    cell.Append(text[i]);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (i + 1 == text.Length || text[i + 1] is '\t' or '\n')
                {
                    at = i + 1;
                    return cell.ToString();
                }
                else
                {
                    break;
                }
            }
        }

        // Not quoted, or a quote that is only part of what the cell says.
        var end = text.IndexOfAny(['\t', '\n'], at);
        if (end < 0)
            end = text.Length;

        var plain = text[at..end];
        at = end;
        return plain;
    }

    // ----- Reading. -----

    [GeneratedRegex(@"^[ \t]*(?:>[ \t]?)*[ \t]*")]
    private static partial Regex LineStart();

    [GeneratedRegex(@"^:?-+:?$")]
    private static partial Regex DashCell();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])[ \t]")]
    private static partial Regex ListMark();

    [GeneratedRegex(@"`[^`]*`|<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex CodeOrBreak();

    /// <summary>The table that line <paramref name="line"/> (from 0) is part of, or null.</summary>
    public static TableInNote? Find(IReadOnlyList<string> lines, int line) =>
        FindAll(lines).FirstOrDefault(x => line >= x.FirstLine && line < x.FirstLine + x.LineCount);

    /// <summary>Every table in a note, in order. What is in fenced code is not a table.</summary>
    public static IEnumerable<TableInNote> FindAll(IReadOnlyList<string> lines)
    {
        var inFence = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var (prefix, rest) = Divide(lines[i]);
            if (rest.StartsWith("```", StringComparison.Ordinal) || rest.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            // A table is headings with a row of dashes under them.
            if (inFence || i + 1 >= lines.Count || !HasBar(rest) || ListMark().IsMatch(rest))
                continue;

            var depth = prefix.Count(c => c == '>');
            if (AlignmentsOf(lines[i + 1], depth) is not { } alignments || AlignmentsOf(lines[i], depth) is not null)
                continue;

            var rows = new List<List<string>> { SplitRow(rest) };
            var next = i + 2;
            for (; next < lines.Count; next++)
            {
                var (before, row) = Divide(lines[next]);
                if (before.Count(c => c == '>') != depth || !HasBar(row))
                    break;

                rows.Add(SplitRow(row));
            }

            // A row with more cells than the headings keeps them all: the table is made as wide as its widest row.
            var columns = Math.Max(alignments.Count, rows.Max(x => x.Count));
            foreach (var row in rows)
                row.AddRange(Enumerable.Repeat(string.Empty, columns - row.Count));

            alignments.AddRange(Enumerable.Repeat(ColumnAlignment.None, columns - alignments.Count));

            yield return new TableInNote(new MarkdownTable(prefix, rows, alignments), i, next - i);
            i = next - 1;
        }
    }

    private static (string Prefix, string Text) Divide(string line)
    {
        var length = LineStart().Match(line).Length;
        return (line[..length], line[length..].TrimEnd());
    }

    /// <summary>Whether the text has a bar that divides cells: one that isn't escaped.</summary>
    private static bool HasBar(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
                i++;
            else if (text[i] == '|')
                return true;
        }

        return false;
    }

    /// <summary>What a row of dashes says about each column, or null when the line isn't one.</summary>
    private static List<ColumnAlignment>? AlignmentsOf(string line, int depth)
    {
        var (prefix, rest) = Divide(line);
        if (prefix.Count(c => c == '>') != depth || !rest.Contains('|'))
            return null;

        var cells = SplitRow(rest);
        if (!cells.All(x => DashCell().IsMatch(x)))
            return null;

        return cells.Select(x => (x.StartsWith(':'), x.EndsWith(':')) switch
        {
            (true, true) => ColumnAlignment.Center,
            (true, false) => ColumnAlignment.Left,
            (false, true) => ColumnAlignment.Right,
            _ => ColumnAlignment.None
        }).ToList();
    }

    /// <summary>
    /// The cells of a row, as they would be typed. A bar escaped with a backslash is part of its cell, and so is one inside
    /// "[[a note|and its text]]", which Jot has always drawn as one link.
    /// </summary>
    private static List<string> SplitRow(string row)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inLink = false;
        var closed = false;
        for (var i = row.StartsWith('|') ? 1 : 0; i < row.Length; i++)
        {
            var c = row[i];
            closed = false;
            if (c == '\\' && i + 1 < row.Length)
            {
                // "\|" is a bar. Any other escape is left as written.
                if (row[i + 1] != '|')
                    cell.Append(c);

                cell.Append(row[++i]);
                continue;
            }

            if (c == '[' && i + 1 < row.Length && row[i + 1] == '[' && row.IndexOf("]]", i + 2, StringComparison.Ordinal) >= 0)
                inLink = true;
            else if (c == ']' && i + 1 < row.Length && row[i + 1] == ']')
                inLink = false;

            if (c == '|' && !inLink)
            {
                cells.Add(CellText(cell.ToString()));
                cell.Clear();
                closed = true;
                continue;
            }

            cell.Append(c);
        }

        // A row needn't end with a bar.
        if (!closed)
            cells.Add(CellText(cell.ToString()));

        return cells;
    }

    /// <summary>A cell as it would be typed: without the spaces around it, and with its "&lt;br&gt;"s as new lines, except in code.</summary>
    private static string CellText(string source) =>
        CodeOrBreak().Replace(source.Trim(), m => m.Value[0] == '`' ? m.Value : "\n");

    // ----- Writing. -----

    /// <summary>The table's lines, with the bars lined up.</summary>
    public List<string> Write()
    {
        var written = _rows.Select(row => row.Select(CellSource).ToList()).ToList();
        var widths = Enumerable.Range(0, ColumnCount)
            .Select(c => Math.Clamp(written.Max(row => row[c].Length), 3, WidestPadding))
            .ToList();

        var dashes = Enumerable.Range(0, ColumnCount).Select(c => _alignments[c] switch
        {
            ColumnAlignment.Left => ":" + new string('-', widths[c] - 1),
            ColumnAlignment.Center => ":" + new string('-', widths[c] - 2) + ":",
            ColumnAlignment.Right => new string('-', widths[c] - 1) + ":",
            _ => new string('-', widths[c])
        });

        string Line(IEnumerable<string> cells) => Prefix + "| " + string.Join(" | ", cells) + " |";

        var lines = new List<string>(RowCount + 1)
        {
            Line(written[0].Select((x, c) => x.PadRight(widths[c]))),
            Line(dashes)
        };

        lines.AddRange(written.Skip(1).Select(row => Line(row.Select((x, c) => x.PadRight(widths[c])))));
        return lines;
    }

    /// <summary>A cell as it goes in the file: new lines as "&lt;br&gt;" and every bar escaped, one already escaped excepted.</summary>
    private static string CellSource(string text)
    {
        text = text.Trim(' ', '\t').Replace("\n", "<br>");
        var result = new StringBuilder(text.Length);
        var backslashes = 0;
        foreach (var c in text)
        {
            if (c == '|' && backslashes % 2 == 0)
                result.Append('\\');

            backslashes = c == '\\' ? backslashes + 1 : 0;
            result.Append(c == '\t' ? ' ' : c);
        }

        return result.ToString();
    }
}
