using Jot.Services.Notes;

namespace Jot.Services.Export;

/// <summary>
/// The Markdown selected in the editor, made to stand on its own: a selection over several lines takes whole lines, rows
/// from the middle of a table bring its headings, and lines from inside a block of code stay code.
/// </summary>
public static class MarkdownSelection
{
    public static string Of(string text, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Length);
        var end = Math.Clamp(start + length, start, text.Length);
        if (end == start)
            return string.Empty;

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var first = text.AsSpan(0, start).Count('\n');
        var last = text.AsSpan(0, end).Count('\n');

        // A selection that ends at the start of a line doesn't take that line in.
        if (last > first && text[end - 1] == '\n')
            last--;

        var fence = FenceAt(lines, first);
        var table = fence is null ? MarkdownTable.Find(lines, first) : null;

        // Part of one line is just those words, unless they are all of it apart from its marks, or it is a table row.
        if (first == last && table is null && fence is null)
        {
            var selected = text[start..end].Trim('\r', '\n');
            var line = lines[first].TrimEnd();
            var lead = line.Length - line.TrimStart(' ', '\t', '#', '>', '-', '*', '+').Length;
            return selected.TrimEnd() == line || selected.TrimEnd() == line[lead..] ? line : selected;
        }

        var result = new List<string>();
        if (fence is not null)
            result.Add(fence);

        if (table is not null && first > table.FirstLine)
        {
            result.Add(lines[table.FirstLine]);

            // From the row of dashes down, it is already there.
            if (first > table.FirstLine + 1)
                result.Add(lines[table.FirstLine + 1]);
        }

        result.AddRange(lines[first..(last + 1)]);

        // Headings alone are only a table with the dashes under them.
        if (MarkdownTable.Find(lines, last) is { } ending && ending.FirstLine == last)
            result.Add(lines[last + 1]);

        if (FenceAt(lines, last + 1) is { } open)
            result.Add(open.TrimStart()[..3]);

        return string.Join('\n', result);
    }

    /// <summary>The opening line of the block of code that line <paramref name="number"/> is inside, or null.</summary>
    public static string? FenceAt(IReadOnlyList<string> lines, int number)
    {
        string? open = null;
        for (var i = 0; i < number && i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (open is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
                open = lines[i];
            else if (open is not null && trimmed.StartsWith(open.TrimStart()[..3], StringComparison.Ordinal))
                open = null;
        }

        return open;
    }
}
