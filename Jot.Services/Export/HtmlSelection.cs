using System.Text;
using System.Xml.Linq;

namespace Jot.Services.Export;

/// <summary>
/// Cuts a page's body down to the text selected in the formatted view, keeping its formatting. The view and the page hold
/// the same words in the same order but lay out their spaces differently, so they are matched on everything but spaces.
/// A table keeps its headings, and the whole of each row the selection reaches.
/// </summary>
public static class HtmlSelection
{
    /// <param name="body">The whole note, as <see cref="NoteHtml.Body"/> makes it.</param>
    /// <param name="before">The text shown ahead of the selection.</param>
    /// <param name="selected">The selected text.</param>
    public static string Keep(string body, string before, string selected)
    {
        var root = XElement.Parse("<main>" + body + "</main>", LoadOptions.PreserveWhitespace);
        var all = Significant(string.Concat(root.DescendantNodes().OfType<XText>().Select(x => x.Value)));
        var wanted = Significant(selected);
        if (wanted.Length == 0)
            return string.Empty;

        var (start, end) = Find(all, wanted, Significant(before).Length);
        var at = 0;
        Cut(root, ref at, start, end, all.Length);
        return string.Concat(root.Nodes().Select(x => x.ToString(SaveOptions.DisableFormatting))).ReplaceLineEndings("\n").Trim();
    }

    /// <summary>The marks that are drawn one way and written another: spaces, the empty-line spacer and checklist boxes.</summary>
    private static bool IsSignificant(char c) => !char.IsWhiteSpace(c) && c is not ('​' or '￼' or '□' or '▣' or '•');

    private static string Significant(string text) => new(text.Where(IsSignificant).ToArray());

    /// <summary>Where the selection is, taking the place nearest to where it was expected when the words are there more than once.</summary>
    private static (int Start, int End) Find(string all, string wanted, int expected)
    {
        if (Nearest(all, wanted, expected) is { } exact)
            return (exact, exact + wanted.Length);

        // Something in the middle is drawn differently: go by how it starts and how it ends.
        var length = Math.Min(wanted.Length, 16);
        var start = Nearest(all, wanted[..length], expected) ?? Math.Min(expected, all.Length);
        var tail = Nearest(all, wanted[^length..], expected + wanted.Length - length);
        var end = tail is { } found && found + length > start ? found + length : Math.Min(start + wanted.Length, all.Length);
        return (start, end);
    }

    private static int? Nearest(string all, string wanted, int expected)
    {
        int? best = null;
        for (var i = all.IndexOf(wanted, StringComparison.Ordinal); i >= 0; i = all.IndexOf(wanted, i + 1, StringComparison.Ordinal))
        {
            if (best is not { } b || Math.Abs(i - expected) < Math.Abs(b - expected))
                best = i;
        }

        return best;
    }

    /// <summary>Takes out what isn't selected. <paramref name="at"/> counts the significant characters passed. True when something of the node is left.</summary>
    private static bool Cut(XElement element, ref int at, int start, int end, int total)
    {
        var name = element.Name.LocalName;
        if (name is "br" or "hr" or "img")
            return (at > start && at < end) || (at == start && start == 0) || (at == end && end == total);

        // A table row is kept whole or not at all, and so is a block of code.
        if (name is "tr" or "pre")
        {
            var length = Significant(element.Value).Length;
            var inside = at < end && at + length > start;
            at += length;
            return inside;
        }

        if (name == "table")
            return CutTable(element, ref at, start, end, total);

        var kept = false;
        var content = false;
        var itemsDropped = 0;
        foreach (var node in element.Nodes().ToList())
        {
            switch (node)
            {
                case XText text:
                    var left = CutText(text.Value, ref at, start, end);
                    content |= left is not null && Significant(left).Length > 0;
                    if (left is null)
                        text.Remove();
                    else
                        text.Value = left;

                    break;

                case XElement child:
                    if (Cut(child, ref at, start, end, total))
                    {
                        content = true;
                    }
                    else
                    {
                        if (child.Name.LocalName == "li" && !kept)
                            itemsDropped++;

                        child.Remove();
                        break;
                    }

                    kept = true;
                    break;
            }
        }

        // A numbered list cut at the top carries on from the number it had reached.
        if (name == "ol" && itemsDropped > 0)
            element.SetAttributeValue("start", itemsDropped + (int?)element.Attribute("start") ?? itemsDropped + 1);

        // Written out as <td></td>, never <td/>, which a browser reads as only the opening tag.
        if (!element.Nodes().Any())
            element.Add(new XText(string.Empty));

        // An empty line between selected things is part of the selection.
        return content || (at > start && at < end && element.Value.Contains('​'));
    }

    private static bool CutTable(XElement table, ref int at, int start, int end, int total)
    {
        var any = false;
        foreach (var section in table.Elements().Where(x => x.Name.LocalName is "thead" or "tbody").ToList())
        {
            var rows = false;
            foreach (var row in section.Elements().ToList())
            {
                var inside = Cut(row, ref at, start, end, total);
                rows |= inside;

                // The headings stay for any row below them, selected or not.
                if (!inside && section.Name.LocalName == "tbody")
                    row.Remove();
            }

            any |= rows;
            if (!rows && section.Name.LocalName == "tbody")
                section.Remove();
        }

        return any;
    }

    /// <summary>What of a piece of text is selected, or null for none.</summary>
    private static string? CutText(string text, ref int at, int start, int end)
    {
        var first = -1;
        var last = -1;
        var begin = at;
        for (var i = 0; i < text.Length; i++)
        {
            if (!IsSignificant(text[i]))
                continue;

            if (at >= start && at < end)
            {
                if (first < 0)
                    first = i;

                last = i;
            }

            at++;
        }

        // Spaces and the like count as selected when there is selection on both sides of them.
        if (at == begin)
            return at > start && at < end ? text : null;

        if (first < 0)
            return null;

        var from = begin >= start ? 0 : first;
        var to = at <= end ? text.Length : last + 1;
        return new StringBuilder(text, from, to - from, to - from).ToString();
    }
}
