namespace Jot.Services.Text;

/// <summary>
/// How deep each line of an indented text (JSON, XML, YAML laid out with indentation) is, so each level can be given its own
/// colour and a group can be seen to start and end. A level is one step of indentation.
/// </summary>
public static class IndentLevels
{
    /// <summary>More lines than this are not given levels: drawing them all would cost more than it shows.</summary>
    public const int MaxLines = 30_000;

    /// <summary>The deepest level kept. Deeper lines count as this one.</summary>
    public const int MaxDepth = 24;

    /// <param name="Depth">The level of each line, in order. Level 0 is not indented.</param>
    /// <param name="Unit">How many characters make one level.</param>
    public sealed record Result(int[] Depth, int Unit);

    /// <summary>
    /// The levels of the lines of <paramref name="text"/>, or null if it has no indentation to show or too many lines. A level
    /// is one step of the smallest indent in the text. A line's level is how far it is indented, so the line that opens a group
    /// ("budget": {, or a YAML list item's dash) is at the outer level and what is in the group is one level in. A blank line
    /// is as deep as the shallower of the lines around it, so a group goes on through it.
    /// </summary>
    public static Result? Of(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length > MaxLines)
            return null;

        var indents = new int[lines.Length];
        var blank = new bool[lines.Length];
        var unit = int.MaxValue;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].AsSpan().TrimEnd('\r');
            var position = 0;
            var indent = 0;
            while (position < line.Length && line[position] is ' ' or '\t')
            {
                indent += line[position] == '\t' ? 4 : 1;
                position++;
            }

            blank[i] = position >= line.Length;
            indents[i] = blank[i] ? 0 : indent;
            if (!blank[i] && indent > 0 && indent < unit)
                unit = indent;
        }

        if (unit == int.MaxValue)
            return null;

        var depth = new int[lines.Length];
        for (var i = 0; i < lines.Length; i++)
            depth[i] = blank[i] ? -1 : Math.Min(MaxDepth, indents[i] / unit);

        // A blank line takes the shallower of the nearest lines with text above and below it.
        var above = 0;
        var last = new int[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            if (depth[i] >= 0)
                above = depth[i];
            last[i] = above;
        }

        var below = 0;
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (depth[i] >= 0)
                below = depth[i];
            else
                depth[i] = Math.Min(last[i], below);
        }

        return new Result(depth, unit);
    }
}
