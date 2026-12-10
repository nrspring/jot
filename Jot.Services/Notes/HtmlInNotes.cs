using System.Net;
using System.Text.RegularExpressions;

namespace Jot.Services.Notes;

/// <summary>
/// HTML typed in a note, turned into the Markdown it stands for before the note is drawn or exported: headings, paragraphs,
/// "div"s, lists, tables, quotes, code, bold, italic and links. The renderers never see the HTML itself, so nothing in a note can
/// run, load or reach anything. Only the tags named here are understood; anything else (a "script", an "iframe", a "form")
/// is shown as typed, as it was before. The note's file is never changed.
/// </summary>
public static partial class HtmlInNotes
{
    private const string BlockNames = "h[1-6]|p|div|section|article|aside|header|footer|main|nav|figure|figcaption|blockquote|pre|ul|ol|dl|table|hr|center|address";

    // A line that begins one of these, up to three spaces in (four would be code), starts an HTML block.
    [GeneratedRegex($@"^ {{0,3}}<(?<name>{BlockNames})(?=[\s/>]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockStart();

    // How far a block is followed looking for its end.
    private const int LongestBlock = 5000;

    /// <summary>
    /// The last line of the HTML block that begins on line <paramref name="start"/>, or null when that line doesn't begin one. A
    /// block ends where its first tag is closed. One that never is runs to the next blank line, as in Markdown.
    /// </summary>
    public static int? BlockEnd(IReadOnlyList<string> lines, int start)
    {
        if (BlockStart().Match(lines[start]) is not { Success: true } begin)
            return null;

        var name = begin.Groups["name"].Value;
        if (name.Equals("hr", StringComparison.OrdinalIgnoreCase))
            return start;

        var opening = new Regex($@"<{name}(?=[\s/>])[^>]*?(?<!/)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var closing = new Regex($@"</{name}\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var depth = 0;
        var limit = Math.Min(lines.Count, start + LongestBlock);
        for (var i = start; i < limit; i++)
        {
            depth += opening.Matches(lines[i]).Count - closing.Matches(lines[i]).Count;
            if (depth <= 0)
                return i;
        }

        for (var i = start + 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0)
                return i - 1;
        }

        return lines.Count - 1;
    }

    /// <summary>The Markdown lines for the HTML block found by <see cref="BlockEnd"/>. Empty when it holds nothing to show.</summary>
    public static List<string> BlockToMarkdown(IReadOnlyList<string> lines, int start, int end)
    {
        var html = string.Join('\n', lines.Skip(start).Take(end - start + 1));
        var markdown = HtmlMarkdown.ToMarkdown(html).Trim('\n');
        return markdown.Length == 0 ? [] : [.. markdown.Split('\n')];
    }

    private const string Tags = "strong|b|em|i|cite|s|del|strike|mark|code|kbd|samp|tt|a|u|ins|sub|sup|small|big|span|font|abbr";

    // ----- Telling what isn't allowed. -----

    // The tags Jot draws: the blocks, the parts of a list or table, the inline ones, and the line break.
    private static readonly HashSet<string> Permitted = new(StringComparer.OrdinalIgnoreCase)
    {
        "h1", "h2", "h3", "h4", "h5", "h6", "p", "div", "section", "article", "aside", "header", "footer", "main", "nav", "figure",
        "figcaption", "blockquote", "pre", "ul", "ol", "dl", "table", "hr", "center", "address",
        "li", "dt", "dd", "thead", "tbody", "tfoot", "tr", "td", "th", "caption", "colgroup", "col", "br",
        "strong", "b", "em", "i", "cite", "s", "del", "strike", "mark", "code", "kbd", "samp", "tt", "a", "u", "ins", "sub", "sup",
        "small", "big", "span", "font", "abbr"
    };

    // Tags that can run code, load or show something from elsewhere, or collect and send what is typed.
    private static readonly HashSet<string> Refused = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "iframe", "frame", "frameset", "object", "embed", "applet", "link", "meta", "base", "form", "input",
        "button", "select", "option", "optgroup", "textarea", "svg", "math", "canvas", "video", "audio", "source", "track",
        "template", "noscript", "head", "title", "portal"
    };

    // Every other HTML tag. A name that is on neither list ("<int>" in "List<int>") is not taken for HTML at all.
    private static readonly HashSet<string> OtherKnown = new(StringComparer.OrdinalIgnoreCase)
    {
        "html", "body", "img", "picture", "details", "summary", "dialog", "label", "fieldset", "legend", "datalist", "output",
        "progress", "meter", "map", "area", "ruby", "rt", "rp", "bdi", "bdo", "wbr", "time", "data", "dfn", "var", "q", "menu",
        "slot", "noframes", "acronym", "basefont", "dir", "marquee", "blink", "nobr"
    };

    /// <summary>A tag in a note that Jot doesn't draw. <paramref name="Refused"/> is for the ones that could do harm, not just ones it has no use for.</summary>
    public readonly record struct DisallowedTag(int Start, int Length, string Name, bool Refused)
    {
        public int End => Start + Length;

        /// <summary>What to tell someone who hovers over it: that it isn't allowed, and why.</summary>
        public string Why => Refused
            ? $"<{Name}> is not allowed in a note. It can run code, load other pages or send what you type, so Jot never draws it or runs it. It is shown as plain text and does nothing. Remove it, or put it in backticks to write about it."
            : $"Jot doesn't draw <{Name}>, so it is shown as plain text. It can use headings, p, div, lists, tables, blockquote, pre, hr, b, i, s, mark, code, kbd and a. Put it in backticks to write about it.";
    }

    // A code span, which is skipped, or a tag.
    [GeneratedRegex(@"(?<code>(?<ticks>`+)[^`\r\n]*?\k<ticks>)|</?(?<name>[A-Za-z][A-Za-z0-9]*)(?:\s[^<>\r\n]*)?/?>")]
    private static partial Regex AnyTag();

    /// <summary>
    /// Where a note's text has HTML tags that Jot won't draw, for showing them to whoever is writing it. Code (fenced or in
    /// backticks) is skipped, and so is anything that merely looks like a tag, such as "&lt;int&gt;" in "List&lt;int&gt;".
    /// </summary>
    public static List<DisallowedTag> Disallowed(string text)
    {
        var found = new List<DisallowedTag>();
        if (!text.Contains('<'))
            return found;

        var inFence = false;
        var at = 0;
        while (at <= text.Length)
        {
            var end = text.IndexOf('\n', at);
            if (end < 0)
                end = text.Length;

            var line = text.AsSpan(at, end - at).TrimStart();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
            }
            else if (!inFence && text.AsSpan(at, end - at).Contains('<'))
            {
                foreach (Match tag in AnyTag().Matches(text, at).TakeWhile(x => x.Index < end))
                {
                    if (tag.Groups["code"].Success || Permitted.Contains(tag.Groups["name"].Value))
                        continue;

                    var name = tag.Groups["name"].Value.ToLowerInvariant();
                    var refused = Refused.Contains(name);
                    if (refused || OtherKnown.Contains(name))
                        found.Add(new DisallowedTag(tag.Index, Math.Min(tag.Length, end - tag.Index), name, refused));
                }
            }

            at = end + 1;
        }

        return found;
    }

    // An inline tag pair with nothing but text between: the innermost ones, so that a pair inside a pair is done first.
    [GeneratedRegex($@"<(?<tag>{Tags})(?<attributes>\s[^<>]*)?>(?<body>[^<]*)</\k<tag>\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pair();

    [GeneratedRegex(@"href\s*=\s*(?:""(?<address>[^""]*)""|'(?<address>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Href();

    /// <summary>
    /// A line of text with its inline HTML ("&lt;b&gt;", "&lt;em&gt;", "&lt;a href&gt;", ...) as Markdown. Tags that only style
    /// (a "span", an underline) are dropped and their words kept. Call it on text outside code.
    /// </summary>
    public static string Inline(string text)
    {
        if (!text.Contains('<'))
            return text;

        // A pair inside a pair becomes Markdown first, which leaves the outer one with nothing but text between.
        for (var pass = 0; pass < 8; pass++)
        {
            var changed = Pair().Replace(text, Inside);
            if (changed == text)
                break;

            text = changed;
        }

        return text;
    }

    private static string Inside(Match pair)
    {
        var body = pair.Groups["body"].Value;
        switch (pair.Groups["tag"].Value.ToLowerInvariant())
        {
            case "strong" or "b":
                return Marked(body, "**");

            case "em" or "i" or "cite":
                return Marked(body, "*");

            case "s" or "del" or "strike":
                return Marked(body, "~~");

            case "mark":
                return Marked(body, "==");

            case "code" or "kbd" or "samp" or "tt":
                if (body.Trim().Length == 0)
                    return body;

                var code = WebUtility.HtmlDecode(body);
                var fence = "`";
                while (code.Contains(fence, StringComparison.Ordinal))
                    fence += "`";

                var pad = code.StartsWith('`') || code.EndsWith('`') ? " " : "";
                return fence + pad + code + pad + fence;

            case "a":
                var address = Href().Match(pair.Groups["attributes"].Value).Groups["address"].Value;
                return Link(body, WebUtility.HtmlDecode(address).Trim());

            default:
                return body;
        }
    }

    /// <summary>Words between marks, with the spaces at their ends moved outside, where Markdown needs them.</summary>
    private static string Marked(string body, string mark)
    {
        var words = body.Trim();
        if (words.Length == 0)
            return body;

        var start = body.Length - body.TrimStart().Length;
        var end = body.Length - body.TrimEnd().Length;
        return body[..start] + mark + words + mark + body[^end..];
    }

    /// <summary>A link to a web or mail address. Any other address (a script, a file, a place in the page) is just its words.</summary>
    private static string Link(string words, string address)
    {
        if (words.Trim().Length == 0 || !NoteInserts.IsWebAddress(address.Replace(" ", "%20")))
            return words;

        var target = address.Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29");
        if (target.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            target = "https://" + target;

        return $"[{words.Replace('[', '(').Replace(']', ')')}]({target})";
    }
}
