using System.Globalization;
using System.Text.RegularExpressions;

namespace Jot.Services.Notes;

/// <summary>A checklist found in a note, and which of the note's lines it is.</summary>
public sealed record ChecklistInNote(MarkdownChecklist List, int FirstLine, int LineCount);

/// <summary>
/// A run of "- [ ]" items in a note, taken apart so it can be changed without touching the dashes and boxes, and written out
/// again. An item keeps what is indented under it and isn't a box of its own (more lines of text, plain bullets, code), which
/// goes wherever the item goes. Items under an item are those after it that are indented further.
/// </summary>
public sealed partial class MarkdownChecklist
{
    private sealed class Item
    {
        public string Indent = string.Empty;
        public string Mark = "-";
        public bool Done;
        public string Text = string.Empty;

        /// <summary>The blank lines between the item before and this one.</summary>
        public int BlankBefore;

        /// <summary>The lines under the item that belong to it, without the quote marks.</summary>
        public List<string> Notes = [];

        public Item Copy() => new() { Indent = Indent, Mark = Mark, Done = Done, Text = Text, BlankBefore = BlankBefore, Notes = [.. Notes] };
    }

    private readonly List<Item> _items;

    /// <summary>For numbered items, the number each level's numbering starts from, by the items' indent width.</summary>
    private readonly Dictionary<int, int> _starts;

    private MarkdownChecklist(string prefix, List<Item> items, Dictionary<int, int> starts)
    {
        Prefix = prefix;
        _items = items;
        _starts = starts;
    }

    /// <summary>The ">" marks of a quote the list is in, which every line starts with.</summary>
    public string Prefix { get; }

    public int Count => _items.Count;

    public string Text(int index) => _items[index].Text;

    public void SetText(int index, string text) => _items[index].Text = text.ReplaceLineEndings(" ");

    public bool IsDone(int index) => _items[index].Done;

    public void SetDone(int index, bool done) => _items[index].Done = done;

    /// <summary>How many lines of its own an item has under it.</summary>
    public int NoteCount(int index) => _items[index].Notes.Count(x => x.Trim().Length > 0);

    /// <summary>The lines under an item that belong to it, moved out to the margin so they can be read on their own.</summary>
    public string Notes(int index)
    {
        var notes = _items[index].Notes;
        var margin = notes.Where(x => x.Trim().Length > 0).Select(x => IndentOf(x).Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', notes.Select(x => x.Length > margin ? x[margin..] : string.Empty)).Trim('\n');
    }

    /// <summary>How far in an item is: 0 for one that is under no other.</summary>
    public int Level(int index)
    {
        var above = new Stack<int>();
        for (var i = 0; i <= index; i++)
        {
            var width = Width(_items[i].Indent);
            while (above.Count > 0 && above.Peek() >= width)
                above.Pop();

            above.Push(width);
        }

        return above.Count - 1;
    }

    /// <summary>The line of the list (from 0) that an item starts on.</summary>
    public int LineOf(int index) => _items.Take(index + 1).Select((x, i) => (i > 0 ? x.BlankBefore : 0) + (i < index ? 1 + x.Notes.Count : 0)).Sum();

    /// <summary>The item that a line of the list (from 0) is part of: its own line, or one under it.</summary>
    public int ItemAtLine(int line)
    {
        var item = 0;
        while (item + 1 < Count && LineOf(item + 1) <= line)
            item++;

        return item;
    }

    public MarkdownChecklist Clone() => new(Prefix, _items.Select(x => x.Copy()).ToList(), new(_starts));

    /// <summary>The place after an item and everything under it.</summary>
    private int End(int index)
    {
        var width = Width(_items[index].Indent);
        var end = index + 1;
        while (end < Count && Width(_items[end].Indent) > width)
            end++;

        return end;
    }

    /// <summary>The item before this one at the same level and under the same item, or -1.</summary>
    private int Previous(int index)
    {
        var level = Level(index);
        for (var i = index - 1; i >= 0; i--)
        {
            var other = Level(i);
            if (other <= level)
                return other == level ? i : -1;
        }

        return -1;
    }

    private int Next(int index)
    {
        var end = End(index);
        return end < Count && Level(end) == Level(index) ? end : -1;
    }

    private int Parent(int index)
    {
        var width = Width(_items[index].Indent);
        for (var i = index - 1; i >= 0; i--)
        {
            if (Width(_items[i].Indent) < width)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Puts a new item after the one at <paramref name="index"/>: its first child when it has items under it, and otherwise
    /// one beside it. Gives where the new item is.
    /// </summary>
    public int AddAfter(int index, string text = "")
    {
        var model = _items[End(index) > index + 1 ? index + 1 : index];
        _items.Insert(index + 1, new Item { Indent = model.Indent, Mark = model.Mark, Text = text });
        return index + 1;
    }

    /// <summary>Takes an item away. What was under it moves out a level. The last item of all stays.</summary>
    public void Delete(int index)
    {
        if (Count == 1)
            return;

        var end = End(index);
        if (end > index + 1)
            Shift(index + 1, end, Width(_items[index].Indent) - Width(_items[index + 1].Indent));

        _items.RemoveAt(index);
    }

    public bool CanMoveUp(int index) => Previous(index) >= 0;

    public bool CanMoveDown(int index) => Next(index) >= 0;

    /// <summary>Changes places with the item before it, each taking what is under it. Gives where the item now is.</summary>
    public int MoveUp(int index)
    {
        var previous = Previous(index);
        if (previous < 0)
            return index;

        Swap(previous, index, End(index));
        return previous;
    }

    public int MoveDown(int index)
    {
        var next = Next(index);
        if (next < 0)
            return index;

        var end = End(next);
        Swap(index, next, end);
        return index + end - next;
    }

    /// <summary>Puts the items from <paramref name="second"/> to <paramref name="end"/> before those from <paramref name="first"/>.</summary>
    private void Swap(int first, int second, int end)
    {
        var moved = _items.GetRange(second, end - second);
        (_items[first].BlankBefore, moved[0].BlankBefore) = (moved[0].BlankBefore, _items[first].BlankBefore);
        _items.RemoveRange(second, end - second);
        _items.InsertRange(first, moved);
    }

    public bool CanIndent(int index) => Previous(index) >= 0;

    public bool CanOutdent(int index) => Parent(index) >= 0;

    /// <summary>Puts an item, and what is under it, under the item before it.</summary>
    public void Indent(int index)
    {
        var previous = Previous(index);
        if (previous < 0)
            return;

        // In line with what is already under that item, and otherwise under its text's start.
        var width = previous + 1 < index
            ? Width(_items[previous + 1].Indent)
            : Width(_items[previous].Indent) + _items[previous].Mark.Length + 1;
        Shift(index, End(index), width - Width(_items[index].Indent));
    }

    public void Outdent(int index)
    {
        var parent = Parent(index);
        if (parent >= 0)
            Shift(index, End(index), Width(_items[parent].Indent) - Width(_items[index].Indent));
    }

    private void Shift(int from, int to, int by)
    {
        string Moved(string indent) => new(' ', Math.Max(Width(indent) + by, 0));

        for (var i = from; i < to; i++)
        {
            var item = _items[i];
            item.Indent = Moved(item.Indent);
            item.Notes = item.Notes.Select(line =>
            {
                var indent = IndentOf(line);
                return line.Trim().Length == 0 ? line : Moved(indent) + line[indent.Length..];
            }).ToList();
        }
    }

    // ----- Reading. -----

    [GeneratedRegex(@"^(?<quote>(?:[ \t]{0,3}>[ \t]?)*)(?<rest>.*)$")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<mark>[-*+]|\d{1,9}[.)])[ \t]+\[(?<box>[ xX])\](?:[ \t]+(?<text>.*))?$")]
    private static partial Regex Task();

    private static (string Quote, string Text) Divide(string line)
    {
        var match = Quoted().Match(line);
        return (match.Groups["quote"].Value, match.Groups["rest"].Value);
    }

    private static string IndentOf(string line) => line[..(line.Length - line.TrimStart(' ', '\t').Length)];

    private static int Width(string indent) => indent.Sum(c => c == '\t' ? 4 : 1);

    private static bool IsFence(string text)
    {
        var trimmed = text.TrimStart();
        return trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);
    }

    /// <summary>The checklist that line <paramref name="line"/> (from 0) is part of, or null.</summary>
    public static ChecklistInNote? Find(IReadOnlyList<string> lines, int line) =>
        FindAll(lines).FirstOrDefault(x => line >= x.FirstLine && line < x.FirstLine + x.LineCount);

    /// <summary>Every checklist in a note, in order. What is in fenced code is not one.</summary>
    public static IEnumerable<ChecklistInNote> FindAll(IReadOnlyList<string> lines)
    {
        var inFence = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var (quote, rest) = Divide(lines[i]);
            if (IsFence(rest))
                inFence = !inFence;
            else if (!inFence && Task().IsMatch(rest))
            {
                var found = Read(lines, i, quote);
                yield return found;
                i += found.LineCount - 1;
            }
        }
    }

    private static ChecklistInNote Read(IReadOnlyList<string> lines, int first, string quote)
    {
        var depth = quote.Count(c => c == '>');
        var items = new List<Item>();
        var starts = new Dictionary<int, int>();
        var blank = new List<string>();
        var inFence = false;
        var end = first;

        for (var i = first; i < lines.Count; i++)
        {
            var (before, rest) = Divide(lines[i]);
            if (before.Count(c => c == '>') != depth)
                break;

            if (rest.Trim().Length == 0)
            {
                blank.Add(rest);
                continue;
            }

            var under = items.Count > 0 && Width(IndentOf(rest)) > Width(items[^1].Indent);
            var task = Task().Match(rest);
            if (!inFence && task.Success)
            {
                var item = new Item
                {
                    Indent = task.Groups["indent"].Value,
                    Mark = task.Groups["mark"].Value,
                    Done = task.Groups["box"].Value != " ",
                    Text = task.Groups["text"].Value.TrimEnd(),
                    BlankBefore = blank.Count
                };
                if (Number(item.Mark) is { } number)
                {
                    var width = Width(item.Indent);
                    starts[width] = starts.TryGetValue(width, out var start) ? Math.Min(start, number) : number;
                }

                items.Add(item);
            }
            else if (under)
            {
                items[^1].Notes.AddRange(blank);
                items[^1].Notes.Add(rest);
                if (IsFence(rest))
                    inFence = !inFence;
            }
            else
            {
                break;
            }

            blank.Clear();
            end = i + 1;
        }

        return new ChecklistInNote(new MarkdownChecklist(quote, items, starts), first, end - first);
    }

    private static int? Number(string mark) =>
        mark.Length > 1 && int.TryParse(mark[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // ----- Writing. -----

    /// <summary>The list's lines. Numbered items are numbered again, unless all of a run had the one number.</summary>
    public List<string> Write()
    {
        var marks = Marks();
        var lines = new List<string>();
        for (var i = 0; i < Count; i++)
        {
            var item = _items[i];
            if (i > 0)
                lines.AddRange(Enumerable.Repeat(Prefix.TrimEnd(), item.BlankBefore));

            lines.Add($"{Prefix}{item.Indent}{marks[i]} [{(item.Done ? 'x' : ' ')}] {item.Text}");
            lines.AddRange(item.Notes.Select(x => x.Length == 0 ? Prefix.TrimEnd() : Prefix + x));
        }

        return lines;
    }

    private string[] Marks()
    {
        var marks = _items.Select(x => x.Mark).ToArray();
        var done = new bool[Count];
        for (var i = 0; i < Count; i++)
        {
            if (done[i] || Number(marks[i]) is null)
                continue;

            var run = new List<int>();
            for (var at = i; at >= 0; at = Next(at))
            {
                done[at] = true;
                if (Number(_items[at].Mark) is not null)
                    run.Add(at);
            }

            if (run.Select(x => Number(_items[x].Mark)).Distinct().Count() < 2)
                continue;

            var number = _starts.GetValueOrDefault(Width(_items[i].Indent), 1);
            foreach (var at in run)
                marks[at] = number++.ToString(CultureInfo.InvariantCulture) + _items[at].Mark[^1];
        }

        return marks;
    }
}
