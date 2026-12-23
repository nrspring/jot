using System.Text;
using Avalonia;

namespace Jot.App.Sections.Project;

/// <summary>One character of a PDF page and where it is drawn, in the page bitmap's pixels.</summary>
public readonly record struct PageChar(char Value, Rect Box);

/// <summary>
/// The text of a PDF page: its characters in the order the PDF gives them, each with its place on the page. A position is a
/// count of characters from the start, as a caret's is.
/// </summary>
public sealed class PageText(IReadOnlyList<PageChar> chars)
{
    public int Length => chars.Count;

    /// <summary>A space or line break the PDF only implies has no box to speak of: it is nothing to point at.</summary>
    private static bool IsDrawn(PageChar c) => !char.IsWhiteSpace(c.Value) && c.Box.Width > 0 && c.Box.Height > 0;

    /// <summary>The character nearest the point, preferring one on the same line; -1 when the page has none.</summary>
    private int Nearest(Point point, out double distance)
    {
        var best = -1;
        var bestScore = double.MaxValue;
        distance = double.MaxValue;
        for (var i = 0; i < chars.Count; i++)
        {
            if (!IsDrawn(chars[i]))
                continue;

            var box = chars[i].Box;
            var dx = Math.Max(0, Math.Max(box.Left - point.X, point.X - box.Right));
            var dy = Math.Max(0, Math.Max(box.Top - point.Y, point.Y - box.Bottom));
            var score = dx + dy * 4;
            if (score >= bestScore)
                continue;

            best = i;
            bestScore = score;
            distance = Math.Max(dx, dy);
        }

        return best;
    }

    /// <summary>The position nearest the point: before or after the nearest character, by which half of it the point is in.</summary>
    public int PositionAt(Point point) =>
        Nearest(point, out _) is var i and >= 0 ? (point.X < chars[i].Box.Center.X ? i : i + 1) : 0;

    /// <summary>True when the point is on, or all but on, some text.</summary>
    public bool IsOverText(Point point) =>
        Nearest(point, out var distance) is var i and >= 0 && distance <= chars[i].Box.Height / 2;

    /// <summary>The word at the point, or the single mark there when it isn't part of a word. Empty away from any text.</summary>
    public (int Start, int End) WordAt(Point point)
    {
        if (!IsOverText(point))
            return default;

        var start = Nearest(point, out _);
        var end = start + 1;
        if (!IsWordCharacter(chars[start].Value))
            return (start, end);

        while (start > 0 && IsWordCharacter(chars[start - 1].Value))
            start--;

        while (end < chars.Count && IsWordCharacter(chars[end].Value))
            end++;

        return (start, end);
    }

    private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c) || c is '_' or '\'' or '’';

    /// <summary>The line at the point. Empty away from any text.</summary>
    public (int Start, int End) LineAt(Point point)
    {
        if (!IsOverText(point))
            return default;

        var start = Nearest(point, out _);
        var end = start + 1;
        while (start > 0 && !IsLineBreak(chars[start - 1].Value))
            start--;

        while (end < chars.Count && !IsLineBreak(chars[end].Value))
            end++;

        return (start, end);
    }

    private static bool IsLineBreak(char c) => c is '\r' or '\n';

    /// <summary>The text from one position to another, with this computer's line breaks.</summary>
    public string Between(int start, int end)
    {
        var text = new StringBuilder();
        for (var i = Math.Max(0, start); i < Math.Min(end, chars.Count); i++)
        {
            var c = chars[i].Value;
            // PDFium's mark for a word hyphenated over two lines.
            if (c is '\u0002' or '\uFFFE')
                text.Append('-');
            else if (c != '\0')
                text.Append(c);
        }

        return text.ToString().ReplaceLineEndings();
    }

    /// <summary>What to shade for a selection: one box for each run of characters along a line.</summary>
    public List<Rect> Highlights(int start, int end)
    {
        var boxes = new List<Rect>();
        Rect? run = null;
        for (var i = Math.Max(0, start); i < Math.Min(end, chars.Count); i++)
        {
            if (!IsDrawn(chars[i]))
                continue;

            var box = chars[i].Box;
            if (run is { } current && Continues(current, box))
            {
                run = current.Union(box);
                continue;
            }

            if (run is { } done)
                boxes.Add(done);

            run = box;
        }

        if (run is { } last)
            boxes.Add(last);

        return boxes;
    }

    /// <summary>On the same line and close by: a wide gap is another column, which isn't shaded across.</summary>
    private static bool Continues(Rect run, Rect next)
    {
        var sameLine = (next.Center.Y >= run.Top && next.Center.Y <= run.Bottom) || (run.Center.Y >= next.Top && run.Center.Y <= next.Bottom);
        var height = Math.Max(run.Height, next.Height);
        return sameLine && next.Left - run.Right < height * 3 && run.Left - next.Right < height;
    }
}
