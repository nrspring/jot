using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace Jot.Services.Notes;

/// <summary>
/// Turns HTML copied from a web page, mail or a word processor into Markdown, so that pasting it into a note keeps its
/// headings, lists, tables, links and emphasis. What Markdown has no way to write (colours, fonts, merged cells) is left
/// behind.
/// </summary>
public static partial class HtmlMarkdown
{
    /// <summary>
    /// The HTML on the clipboard, from the bytes of the clipboard's format. Windows puts a header saying which bytes are
    /// the page in front of it (see <see cref="Export.ClipboardHtml"/>); elsewhere the bytes are the HTML itself.
    /// </summary>
    public static string FromClipboard(byte[] data)
    {
        // Firefox on Linux puts it there as UTF-16.
        if (data is [0xFF, 0xFE, ..])
            return Encoding.Unicode.GetString(data, 2, data.Length - 2).TrimEnd('\0');

        var text = Encoding.UTF8.GetString(data).TrimEnd('\0').TrimStart('\uFEFF');
        if (!text.StartsWith("Version:", StringComparison.Ordinal))
            return text;

        // The numbers count bytes, not characters.
        int? Offset(string name) =>
            Regex.Match(text, name + @":\s*(\d+)") is { Success: true } m && int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var at)
                && at <= data.Length ? at : null;

        if (Offset("StartFragment") is { } start && Offset("EndFragment") is { } end && end >= start)
            return Encoding.UTF8.GetString(data, start, end - start).TrimEnd('\0');

        var tag = text.IndexOf('<');
        return tag < 0 ? string.Empty : text[tag..];
    }

    /// <summary>
    /// The HTML as Markdown, or null when it has no formatting that Markdown can keep, and so the plain text beside it
    /// should be pasted instead. That is so for text copied from a code editor, which comes as coloured HTML.
    /// </summary>
    public static string? Convert(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        // A code editor copies its text as coloured HTML, keeping the white space. It is code, not a formatted page.
        var first = document.DocumentNode.Descendants()
            .FirstOrDefault(x => x.NodeType == HtmlNodeType.Element && x.Name is not ("html" or "body" or "meta" or "head"));
        if (first?.Name == "div" && Writer.CssValue(first, "white-space") == "pre")
            return null;

        var writer = new Writer();
        var markdown = string.Join("\n\n", writer.Blocks(document.DocumentNode, default));
        return writer.Formatted && markdown.Length > 0 ? markdown : null;
    }

    /// <summary>
    /// The HTML as Markdown whether or not it has formatting. For HTML typed in a note, where even a plain "div" is to be
    /// shown as its words. Scripts, frames, forms and the like are left out, as when pasting.
    /// </summary>
    public static string ToMarkdown(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);
        return string.Join("\n\n", new Writer().Blocks(document.DocumentNode, default));
    }

    /// <summary>Whether Markdown needs lines of its own, rather than going in the middle of one.</summary>
    public static bool IsBlock(string markdown) =>
        markdown.Contains('\n') || markdown.StartsWith('#') || markdown.StartsWith('|') || markdown.StartsWith('>')
        || markdown.StartsWith("```", StringComparison.Ordinal) || markdown == "---" || ListStart().IsMatch(markdown);

    /// <summary>The style that text is already in, so that it isn't marked twice.</summary>
    private readonly record struct Style(bool Bold, bool Italic, bool Struck, bool Link, bool Heading, bool Cell);

    // Stands for a "<br>" until the paragraph it is in is put together.
    private const char Break = '\u0001';

    [GeneratedRegex(@"[ \t\r\n\f]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@" *\u0001 *")]
    private static partial Regex SpacedBreak();

    // What Markdown would read as formatting. Only what the formatted view can show escaped is escaped: it draws "\#" or
    // "\[" with the backslash. An underscore inside a word isn't formatting, and a web address is left as it is.
    [GeneratedRegex(@"(?<address>(?:https?://|www\.)\S+)|\\(?=[\\*_~])|\*|(?<![\p{L}\p{N}])_|_(?![\p{L}\p{N}])|~(?=~)|(?<=~)~")]
    private static partial Regex InlineMarks();

    // A "<" that would begin a tag. It, and a "#" or ">" that begins a paragraph, is followed or led by a character that
    // takes no room, which stops it being read as anything but itself.
    [GeneratedRegex(@"<(?=[A-Za-z/!])")]
    private static partial Regex TagStart();

    private const string Unseen = "\u200B";

    [GeneratedRegex(@"^(?:\d{1,9}[.)]|-) ")]
    private static partial Regex ListStart();

    [GeneratedRegex(@"level(\d+)")]
    private static partial Regex WordLevel();

    [GeneratedRegex(@"(?:^|;)\s*([-a-z]+)\s*:\s*([^;]*)", RegexOptions.IgnoreCase)]
    private static partial Regex Declaration();

    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "head", "title", "meta", "link", "template", "noscript", "button", "select", "option",
        "textarea", "svg", "canvas", "iframe", "object", "embed", "audio", "video", "#comment", "o:p"
    };

    private static readonly HashSet<string> BlockNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "body", "caption", "center", "dd", "details", "dialog", "div", "dl",
        "dt", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr",
        "html", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "table", "tbody", "td", "tfoot",
        "th", "thead", "tr", "ul"
    };

    private sealed class Writer
    {
        /// <summary>Whether anything was found that plain text would lose.</summary>
        public bool Formatted { get; private set; }

        // ----- Blocks. -----

        /// <summary>What is in a node, as the blocks of Markdown that a blank line goes between.</summary>
        public List<string> Blocks(HtmlNode node, Style style)
        {
            var blocks = new List<string>();
            var line = new StringBuilder();
            var wordList = false;

            void EndParagraph()
            {
                var paragraph = Paragraph(line.ToString());
                if (paragraph.Length > 0)
                    blocks.Add(paragraph);

                line.Clear();
            }

            foreach (var child in node.ChildNodes)
            {
                if (Skipped(child))
                    continue;

                // Something like a link or a "<b>" can hold whole blocks, and then they are what matters.
                if (!IsBlock(child) && !HoldsBlocks(child))
                {
                    Inline(child, style, line);
                    if (line.ToString().AsSpan().ContainsAnyExcept(' '))
                        wordList = false;

                    continue;
                }

                EndParagraph();
                if (WordItem(child, style) is { } item)
                {
                    // One item under another is the same list.
                    if (wordList)
                        blocks[^1] += "\n" + item;
                    else
                        blocks.Add(item);

                    wordList = true;
                    continue;
                }

                wordList = false;
                blocks.AddRange(Block(child, style));
            }

            EndParagraph();
            return blocks;
        }

        /// <summary>
        /// Word has no lists in what it copies: each item is a paragraph saying which level it is at, with its mark as text
        /// that is to be left out. Null when the node isn't one.
        /// </summary>
        private string? WordItem(HtmlNode node, Style style)
        {
            if (node.Name != "p" || WordLevel().Match(CssValue(node, "mso-list") ?? "") is not { Success: true } level)
                return null;

            var content = Blocks(node, style);
            if (content.Count == 0)
                return null;

            var mark = node.Descendants()
                .FirstOrDefault(x => CssValue(x, "mso-list")?.Equals("Ignore", StringComparison.OrdinalIgnoreCase) == true);
            var number = Regex.Match(HtmlEntity.DeEntitize(mark?.InnerText ?? "").Trim(), @"^(\d+)[.)]");

            Formatted = true;
            var depth = Math.Clamp(int.Parse(level.Groups[1].Value, CultureInfo.InvariantCulture), 1, 9) - 1;
            return new string(' ', depth * 3) + Item(number.Success ? number.Groups[1].Value + ". " : "- ", content);
        }

        private IEnumerable<string> Block(HtmlNode node, Style style)
        {
            var name = node.Name.ToLowerInvariant();
            switch (name)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    var line = new StringBuilder();
                    foreach (var child in node.ChildNodes)
                        Inline(child, style with { Heading = true }, line);

                    var heading = Spaces().Replace(line.ToString().Replace(Break, ' '), " ").Trim();
                    if (heading.Length == 0)
                        return [];

                    Formatted = true;
                    return [style.Cell ? $"**{heading}**" : new string('#', name[1] - '0') + " " + heading];

                case "ul" or "ol" or "menu":
                    return List(node, style);

                case "li":
                    // An item copied without its list.
                    Formatted = true;
                    return [Item("- ", Blocks(node, style))];

                case "table":
                    return Table(node, style);

                case "pre":
                    return Code(node, style);

                case "hr":
                    Formatted = true;
                    return ["---"];

                case "blockquote":
                    var quoted = Blocks(node, style);
                    if (quoted.Count == 0)
                        return [];

                    Formatted = true;
                    var lines = string.Join("\n\n", quoted).Split('\n');
                    return [string.Join('\n', lines.Select(x => x.Length == 0 ? ">" : "> " + x))];

                default:
                    return Blocks(node, Styled(node, style));
            }
        }

        private IEnumerable<string> List(HtmlNode list, Style style)
        {
            var ordered = list.Name.Equals("ol", StringComparison.OrdinalIgnoreCase);
            var number = ordered ? list.GetAttributeValue("start", 1) : 0;
            var items = new List<string>();
            foreach (var child in list.ChildNodes)
            {
                if (Skipped(child))
                    continue;

                if (child.Name.Equals("li", StringComparison.OrdinalIgnoreCase))
                {
                    var content = Blocks(child, Styled(child, style));
                    if (content.Count > 0)
                        items.Add(Item(ordered ? $"{number++}. " : "- ", content));
                }
                else if (Block(child, style).ToList() is { Count: > 0 } nested)
                {
                    // A list put straight inside a list, as some editors write one under an item.
                    var text = string.Join('\n', nested);
                    items.Add(items.Count > 0 ? Indent(text, ordered ? "   " : "  ") : text);
                }
            }

            if (items.Count == 0)
                return [];

            Formatted = true;
            return [string.Join('\n', items)];
        }

        /// <summary>A list item: the mark, then what is in it, with the lines after the first indented to line up.</summary>
        private static string Item(string mark, List<string> content)
        {
            var text = new StringBuilder();
            for (var i = 0; i < content.Count; i++)
            {
                // A list under the item's words follows them directly; anything else is set apart.
                if (i > 0)
                    text.Append(IsList(content[i]) ? "\n" : "\n\n");

                text.Append(content[i]);
            }

            return mark + Indent(text.ToString(), new string(' ', mark.Length))[mark.Length..];
        }

        private static bool IsList(string block) => ListStart().IsMatch(block);

        private static string Indent(string text, string indent) =>
            string.Join('\n', text.Split('\n').Select(x => x.Length == 0 ? x : indent + x));

        private IEnumerable<string> Code(HtmlNode pre, Style style)
        {
            var text = new StringBuilder();
            Raw(pre, text);
            var code = text.ToString().ReplaceLineEndings("\n").Replace('\u00A0', ' ').Trim('\n');
            if (code.Trim().Length == 0)
                return [];

            Formatted = true;

            // A table cell is one line, so each line of code in one is marked by itself.
            if (style.Cell)
                return code.Split('\n').Where(x => x.Trim().Length > 0).Select(x => x.Contains('`') ? $"`` {x} ``" : $"`{x}`").ToList();

            // "language-csharp" or "lang-csharp", on the block or the "code" inside it.
            var classes = pre.GetAttributeValue("class", "") + " " + pre.Element("code")?.GetAttributeValue("class", "");
            var language = Regex.Match(classes, @"(?:^|\s)lang(?:uage)?-([\w+#.-]+)").Groups[1].Value;
            var fence = "```";
            while (code.Contains(fence, StringComparison.Ordinal))
                fence += "`";

            return [$"{fence}{language}\n{code}\n{fence}"];
        }

        /// <summary>The text inside code, as it is.</summary>
        private static void Raw(HtmlNode node, StringBuilder text)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child is HtmlTextNode words)
                {
                    text.Append(HtmlEntity.DeEntitize(words.Text));
                }
                else if (child.Name.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    text.Append('\n');
                }
                else if (!Skipped(child))
                {
                    // Code editors put each line in a block of its own.
                    var block = child.Name is "div" or "p" or "li" or "tr";
                    if (block && text.Length > 0 && text[^1] != '\n')
                        text.Append('\n');

                    Raw(child, text);
                }
            }
        }

        // ----- Tables. -----

        private IEnumerable<string> Table(HtmlNode table, Style style)
        {
            // This table's own rows: not those of a table inside one of its cells.
            var rows = table.Descendants("tr").Where(x => x.Ancestors("table").First() == table).ToList();
            var cellRows = rows.Select(row => row.ChildNodes.Where(x => x.Name is "td" or "th" && !Skipped(x)).ToList()).ToList();

            // A table used to lay out a page, as mail often is, has other tables in it or only one column: its cells are
            // just more text.
            if (table.Descendants("table").Any() || cellRows.All(x => x.Count < 2)
                || table.GetAttributeValue("role", "") is "presentation" or "none")
            {
                return cellRows.SelectMany(x => x).SelectMany(cell => Blocks(cell, Styled(cell, style)))
                    .Concat(Caption(table, style))
                    .ToList();
            }

            var cells = new List<List<string>>();

            // How each column is lined up under its heading; null once two of its cells differ.
            var alignments = new Dictionary<int, ColumnAlignment?>();

            // Columns taken by a cell from a row above that spans down into this one.
            var spanned = new Dictionary<int, int>();
            foreach (var row in cellRows)
            {
                var written = new List<string>();

                void FillSpanned()
                {
                    while (spanned.TryGetValue(written.Count, out var left) && left > 0)
                    {
                        spanned[written.Count] = left - 1;
                        written.Add(string.Empty);
                    }
                }

                foreach (var cell in row)
                {
                    FillSpanned();

                    // A heading row is already shown in bold.
                    var inside = Styled(cell, style) with { Cell = true };
                    if (cells.Count == 0)
                        inside = inside with { Heading = true };

                    if (cells.Count > 0)
                    {
                        var alignment = Alignment(cell);
                        if (!alignments.TryAdd(written.Count, alignment) && alignments[written.Count] != alignment)
                            alignments[written.Count] = null;
                    }

                    var down = Math.Clamp(cell.GetAttributeValue("rowspan", 1), 1, 1000) - 1;
                    var across = Math.Clamp(cell.GetAttributeValue("colspan", 1), 1, 100);
                    for (var i = 0; i < across; i++)
                    {
                        if (down > 0)
                            spanned[written.Count] = down;

                        written.Add(i == 0 ? CellText(cell, inside) : string.Empty);
                    }
                }

                FillSpanned();
                if (written.Any(x => x.Length > 0))
                    cells.Add(written);
            }

            if (cells.Count == 0)
                return Caption(table, style);

            Formatted = true;
            var made = MarkdownTable.FromCells(cells);
            foreach (var (column, alignment) in alignments)
            {
                if (column < made.ColumnCount && alignment is { } lined)
                    made.Align(column, lined);
            }

            return Caption(table, style).Append(string.Join('\n', made.Write())).ToList();
        }

        private IEnumerable<string> Caption(HtmlNode table, Style style) =>
            table.Element("caption") is { } caption ? Blocks(caption, style) : [];

        /// <summary>A cell is one line in Markdown, so what is in it is joined by line breaks, and a list keeps its marks.</summary>
        private string CellText(HtmlNode cell, Style style) =>
            string.Join('\n', string.Join('\n', Blocks(cell, style))
                .Split('\n')
                .Select(x => x.Trim())
                .Where(x => x.Length > 0));

        /// <summary>The way a column is lined up, where it isn't the usual way.</summary>
        private static ColumnAlignment? Alignment(HtmlNode cell)
        {
            var align = CssValue(cell, "text-align") ?? cell.GetAttributeValue("align", "");
            return align.ToLowerInvariant() switch
            {
                "center" => ColumnAlignment.Center,
                "right" or "end" => ColumnAlignment.Right,
                _ => null
            };
        }

        // ----- Inline. -----

        private void Inline(HtmlNode node, Style style, StringBuilder line)
        {
            if (node is HtmlTextNode text)
            {
                // White space in HTML is one space; a non-breaking one is kept apart from it until the paragraph is made.
                var words = Spaces().Replace(HtmlEntity.DeEntitize(text.Text), " ").Replace(Unseen, "");
                words = InlineMarks().Replace(words, m => m.Groups["address"].Success ? m.Value : "\\" + m.Value);
                words = TagStart().Replace(words, "<" + Unseen);

                // Square brackets would end a link's words early.
                if (style.Link)
                    words = words.Replace('[', '(').Replace(']', ')');

                line.Append(words);
                return;
            }

            if (node.NodeType != HtmlNodeType.Element || Skipped(node))
                return;

            switch (node.Name.ToLowerInvariant())
            {
                case "br":
                    line.Append(Break);
                    return;

                case "img":
                    Picture(node, line);
                    return;

                case "input":
                    if (node.GetAttributeValue("type", "").Equals("checkbox", StringComparison.OrdinalIgnoreCase))
                    {
                        Formatted = true;
                        line.Append(node.Attributes.Contains("checked") ? "[x] " : "[ ] ");
                    }

                    return;

                case "code" or "kbd" or "samp" or "tt":
                    InlineCode(node, line);
                    return;

                case "a":
                    Link(node, style, line);
                    return;
            }

            var inside = Styled(node, style);
            var mark = "";
            if (inside.Bold && !style.Bold && !style.Heading)
                mark += "**";

            if (inside.Italic && !style.Italic)
                mark += "*";

            if (inside.Struck && !style.Struck)
                mark += "~~";

            if (node.Name.Equals("mark", StringComparison.OrdinalIgnoreCase))
                mark += "==";

            var content = new StringBuilder();
            foreach (var child in node.ChildNodes)
                Inline(child, inside, content);

            // A block met here is inside something inline inside a block, and still starts a line of its own.
            if (IsBlock(node))
                line.Append(Break).Append(content).Append(Break);
            else if (mark.Length > 0)
                Wrap(line, content.ToString(), mark);
            else
                line.Append(content);
        }

        /// <summary>The style inside a node: from its name, and from its CSS, which can also take a style away.</summary>
        private static Style Styled(HtmlNode node, Style style)
        {
            var name = node.Name.ToLowerInvariant();
            if (name is "b" or "strong")
                style = style with { Bold = true };
            else if (name is "i" or "em" or "cite" or "dfn")
                style = style with { Italic = true };
            else if (name is "s" or "strike" or "del")
                style = style with { Struck = true };

            // Google Docs wraps what it copies in a "<b>" that says it isn't bold.
            if (CssValue(node, "font-weight") is { } weight)
            {
                var bold = weight.StartsWith("bold", StringComparison.OrdinalIgnoreCase)
                           || (int.TryParse(weight, CultureInfo.InvariantCulture, out var number) && number >= 600);

                // A heading cell or a title is bold by its styling, which Markdown shows anyway.
                if (name is not ("div" or "p" or "td" or "th" or "tr" or "table" or "tbody" or "thead" or "li" or "ul" or "ol"))
                    style = style with { Bold = bold };
            }

            if (CssValue(node, "font-style") is { } slant && name is "span" or "i" or "em" or "b" or "strong" or "font")
                style = style with { Italic = slant is "italic" or "oblique" };

            if (name == "span" && (CssValue(node, "text-decoration-line") ?? CssValue(node, "text-decoration"))?.Contains("line-through", StringComparison.OrdinalIgnoreCase) == true)
                style = style with { Struck = true };

            return style;
        }

        /// <summary>Puts marks around words. Spaces and breaks go outside them, where Markdown needs them to be.</summary>
        private void Wrap(StringBuilder line, string content, string mark)
        {
            var start = 0;
            while (start < content.Length && (char.IsWhiteSpace(content[start]) || content[start] == Break))
                start++;

            var end = content.Length;
            while (end > start && (char.IsWhiteSpace(content[end - 1]) || content[end - 1] == Break))
                end--;

            if (start == end)
            {
                line.Append(content);
                return;
            }

            Formatted = true;
            var closing = new string(mark.Reverse().ToArray());

            // Marks don't run over a line break, so each line is marked by itself.
            var words = content[start..end].Split(Break);
            var marked = string.Join(Break, words.Select(x => x.Trim().Length == 0 ? x : mark + x.Trim() + closing));
            line.Append(content.AsSpan(0, start));

            // Words straight after others in the same style carry it on: "**a****b**" would not be read as bold.
            if (start == 0 && marked.StartsWith(mark, StringComparison.Ordinal) && EndsWithMark(line, closing))
            {
                line.Length -= closing.Length;
                marked = marked[mark.Length..];
            }

            line.Append(marked);
            line.Append(content.AsSpan(end));
        }

        private static bool EndsWithMark(StringBuilder line, string mark)
        {
            var before = line.Length - mark.Length - 1;
            return before >= 0 && line.ToString(before + 1, mark.Length) == mark && line[before] is not ('*' or '~' or '=' or '\\');
        }

        private void Link(HtmlNode node, Style style, StringBuilder line)
        {
            var content = new StringBuilder();
            foreach (var child in node.ChildNodes)
                Inline(child, Styled(node, style) with { Link = true }, content);

            var address = HtmlEntity.DeEntitize(node.GetAttributeValue("href", "")).Trim();
            var words = content.ToString();

            // A link within the page it was copied from, or one that runs a script, has nowhere to go from a note.
            if (style.Link || !NoteInserts.IsWebAddress(address.Replace(" ", "%20")) || words.Trim(' ', '\u00A0', Break).Length == 0)
            {
                line.Append(words);
                return;
            }

            Formatted = true;
            if (words.StartsWith(' '))
                line.Append(' ');

            var label = words.Replace(Break, ' ').Trim();
            var plain = HtmlEntity.DeEntitize(node.InnerText).Trim();
            var target = address.Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29");
            if (target.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                target = "https://" + target;

            // An address shown as itself is written as it is, which makes it a link.
            line.Append(plain == address && address.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? address : $"[{label}]({target})");

            if (words.EndsWith(' '))
                line.Append(' ');
        }

        /// <summary>A picture on the web is linked to where it is. One that came inside the HTML is left out.</summary>
        private void Picture(HtmlNode node, StringBuilder line)
        {
            var address = HtmlEntity.DeEntitize(node.GetAttributeValue("src", "")).Trim();
            if (!address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return;

            // The dot-sized pictures that pages use to count readers are not part of the page.
            if (node.GetAttributeValue("width", "") is "0" or "1" || node.GetAttributeValue("height", "") is "0" or "1")
                return;

            Formatted = true;
            var target = address.Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29");
            line.Append(NoteInserts.Picture(HtmlEntity.DeEntitize(node.GetAttributeValue("alt", "")), target));
        }

        private void InlineCode(HtmlNode node, StringBuilder line)
        {
            var text = new StringBuilder();
            Raw(node, text);
            var code = Spaces().Replace(text.ToString(), " ").Replace('\u00A0', ' ');
            if (code.Trim().Length == 0)
            {
                line.Append(code);
                return;
            }

            Formatted = true;
            var fence = "`";
            while (code.Contains(fence, StringComparison.Ordinal))
                fence += "`";

            var pad = code.StartsWith('`') || code.EndsWith('`') ? " " : "";
            line.Append(fence).Append(pad).Append(code).Append(pad).Append(fence);
        }

        /// <summary>The words of a paragraph as a line of Markdown, with "&lt;br&gt;" where the page started a new one.</summary>
        private static string Paragraph(string text)
        {
            text = SpacedBreak().Replace(Spaces().Replace(text, " "), Break.ToString());
            var lines = text.Split(Break).Select(x => x.Replace('\u00A0', ' ').Trim()).ToList();

            // Breaks at the ends only add space, which the gap between blocks already does.
            while (lines.Count > 0 && lines[0].Length == 0)
                lines.RemoveAt(0);

            while (lines.Count > 0 && lines[^1].Length == 0)
                lines.RemoveAt(lines.Count - 1);

            var paragraph = string.Join("<br>", lines);

            // These would make it a heading, a quote or a boxed note.
            return paragraph.StartsWith('#') || paragraph.StartsWith('>') || paragraph.StartsWith("<" + Unseen, StringComparison.Ordinal)
                ? Unseen + paragraph
                : paragraph;
        }

        // ----- Nodes. -----

        private static bool IsBlock(HtmlNode node) => node.NodeType == HtmlNodeType.Element && BlockNames.Contains(node.Name);

        private static bool HoldsBlocks(HtmlNode node) => node.NodeType == HtmlNodeType.Element && node.Descendants().Any(IsBlock);

        /// <summary>What isn't part of what the page shows.</summary>
        private static bool Skipped(HtmlNode node) =>
            Dropped.Contains(node.Name)
            || (node.NodeType == HtmlNodeType.Element
                && (node.Attributes.Contains("hidden")
                    || CssValue(node, "display")?.Equals("none", StringComparison.OrdinalIgnoreCase) == true
                    // Word writes its list marks as text, marked to be left out.
                    || CssValue(node, "mso-list")?.Equals("Ignore", StringComparison.OrdinalIgnoreCase) == true));

        public static string? CssValue(HtmlNode node, string property)
        {
            var style = node.GetAttributeValue("style", "");
            if (style.Length == 0)
                return null;

            return Declaration().Matches(HtmlEntity.DeEntitize(style))
                .LastOrDefault(x => x.Groups[1].Value.Equals(property, StringComparison.OrdinalIgnoreCase))
                ?.Groups[2].Value.Replace("!important", "").Trim();
        }
    }
}
