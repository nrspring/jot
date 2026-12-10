using System.Text;
using System.Text.RegularExpressions;
using Jot.Services.Notes;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

/// <summary>Gets a note's Markdown ready to be drawn. The file itself is never changed.</summary>
public static partial class NoteMarkdown
{
    // "- [ ] item" and "- [x] item": the renderer doesn't know task lists, so they are drawn with a box instead. They are plain geometric shapes: the ballot-box characters turn into coloured emoji.
    [GeneratedRegex(@"^(\s*(?:[-*+]|\d+\.)\s+)\[( |x|X)\](?=\s)")]
    private static partial Regex TaskItem();

    /// <summary>The start of the link a task's box is drawn as. The number after it is the task's line in the note.</summary>
    public const string TaskLinkPrefix = "jot-task:";

    // "![alt](My%20Notes.assets/a.png)": the file keeps the escaped link (that is what other Markdown tools expect), but the renderer
    // looks the picture up by the text as written and doesn't undo the escapes, so a link to a local file is unescaped for drawing.
    [GeneratedRegex(@"(!\[[^\]]*\]\()([^)\s]*%[^)\s]*)(\))")]
    private static partial Regex EscapedImageLink();

    // "[text](target)" and "![alt](target)": what an embedded note's own links need rewriting for, because they are relative to where that note is.
    [GeneratedRegex(@"(!?\[[^\]]*\]\()([^)\s]+)(\))")]
    private static partial Regex AnyLink();

    // "[[Note]]", "[[Note#Heading]]", "[[Note|text]]", and the same with a "!" in front to show what it names.
    [GeneratedRegex(@"(!?)\[\[([^\]\r\n]+)\]\]")]
    private static partial Regex WikiLink();

    // A line holding only "![[Note]]": the note is shown there.
    [GeneratedRegex(@"^\s*!\[\[([^\]\r\n]+)\]\]\s*$")]
    private static partial Regex EmbedLine();

    [GeneratedRegex(@"`[^`\r\n]*`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*\s*$")]
    private static partial Regex Heading();

    // Text that is already a link, or is code, or is HTML-ish: a bare address inside any of these is left alone.
    [GeneratedRegex(@"`[^`\r\n]*`|!?\[[^\]\r\n]*\]\([^)\r\n]*\)|<[^>\r\n]+>|^\s*\[[^\]]+\]:.*$")]
    private static partial Regex LeaveAlone();

    [GeneratedRegex(@"^https?://[^\s<>]+$", RegexOptions.IgnoreCase)]
    private static partial Regex AngleAddress();

    // A web address typed as plain text: "https://example.com/a?b=1" or "www.example.com".
    [GeneratedRegex(@"(?<![\w/@.=""'<])(?:https?://|www\.)[^\s<>\uE000]+", RegexOptions.IgnoreCase)]
    private static partial Regex BareAddress();

    /// <summary>
    /// A character that takes no room across but is not white space, so a line holding it is drawn as an empty one. Copying
    /// from the formatted view takes it out again.
    /// </summary>
    public const string Spacer = "\u200B";

    // A line that begins with "<br>", after any quote and list marks. The renderer takes a line starting "<" for a boxed note.
    [GeneratedRegex(@"^(\s*(?:>\s*)*(?:(?:[-*+]|\d+\.)\s+)?)(?=<br\s*/?>)", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingBreak();

    [GeneratedRegex(@"^(?:<br\s*/?>\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingBreaks();

    // A line holding only "<br>"s, in or out of a quote.
    [GeneratedRegex(@"^(\s*(?:>\s*)*)(?:<br\s*/?>\s*)+$", RegexOptions.IgnoreCase)]
    private static partial Regex BreakLine();

    [GeneratedRegex(@"<br", RegexOptions.IgnoreCase)]
    private static partial Regex BreakStart();

    // "2. item" and later: a list carrying on, which anything put before it would start again from 1.
    [GeneratedRegex(@"^(?!1\.)\d+\.\s")]
    private static partial Regex LaterNumber();

    /// <summary>
    /// Stands for a bar that is part of a table cell, "\|" in the file: the renderer divides a row at every bar, escaped or not,
    /// so the bar is hidden from it and put back as the cell is drawn.
    /// </summary>
    public const string CellBar = "\uE000";

    /// <summary>
    /// A character put unseen in the first heading of each of the note's own tables, saying which table it is, so that one
    /// clicked in the formatted view can be found in the text. The first table has this one, the next the one after, and so on.
    /// </summary>
    public const char FirstTableMark = '\uE100';

    public const char LastTableMark = '\uE6FF';

    // A bar with an odd number of backslashes before it; the last of them is what escapes it.
    [GeneratedRegex(@"(?<!\\)((?:\\\\)*)\\\|")]
    private static partial Regex EscapedBar();

    /// <summary>How many notes deep an embed is followed: a note shown in a note shown in a note.</summary>
    private const int MaxEmbedDepth = 3;

    private sealed record Context(NoteLinks? Links, string HostFolder, HashSet<string> Open, bool Export);

    private static string UnescapeLocalImage(Match m)
    {
        var target = m.Groups[2].Value;
        if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return m.Value;

        return m.Groups[1].Value + Uri.UnescapeDataString(target) + m.Groups[3].Value;
    }

    /// <summary>
    /// The note's text with the task on line <paramref name="number"/> (from 0) ticked, or unticked if it was ticked. Null when
    /// that line isn't a task. Nothing else changes, line endings included.
    /// </summary>
    public static string? ToggleTask(string markdown, int number)
    {
        var start = 0;
        for (var i = 0; i < number; i++)
        {
            start = markdown.IndexOf('\n', start) + 1;
            if (start == 0)
                return null;
        }

        if (number < 0)
            return null;

        var end = markdown.IndexOf('\n', start);
        var task = TaskItem().Match(end < 0 ? markdown[start..] : markdown[start..end]);
        if (!task.Success)
            return null;

        var mark = start + task.Groups[2].Index;
        return string.Concat(markdown.AsSpan(0, mark), markdown[mark] == ' ' ? "x" : " ", markdown.AsSpan(mark + 1));
    }

    /// <param name="markdown">The note's text.</param>
    /// <param name="links">Finds the notes that <c>[[links]]</c> and <c>![[embeds]]</c> name. Without it they are left as written.</param>
    /// <param name="documentPath">Where the note is, relative to the project folder.</param>
    public static string ForDisplay(string markdown, NoteLinks? links = null, string documentPath = "") =>
        Prepare(markdown, links, documentPath, export: false);

    /// <summary>
    /// The note's text ready to be turned into a web page: links between notes, embedded notes, checklist boxes and extra
    /// blank lines as in the formatted view, without what is only there to get round the view's renderer.
    /// </summary>
    public static string ForExport(string markdown, NoteLinks? links = null, string documentPath = "") =>
        Prepare(markdown, links, documentPath, export: true);

    private static string Prepare(string markdown, NoteLinks? links, string documentPath, bool export)
    {
        if (string.IsNullOrEmpty(markdown))
            return markdown;

        var host = Path.GetDirectoryName(documentPath) ?? string.Empty;
        var context = new Context(links, host, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { documentPath }, export);
        return string.Join('\n', Render(markdown, host, context, 0));
    }

    /// <summary>The lines to draw for a note's text. <paramref name="sourceFolder"/> is where that text came from, which differs from the open note's folder inside an embed.</summary>
    private static List<string> Render(string markdown, string sourceFolder, Context context, int depth)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var output = new List<string>(lines.Length);
        var inFence = false;
        var elsewhere = !SamePlace(sourceFolder, context.HostFolder);
        var blanks = 0;
        var started = false;
        var tables = MarkdownTable.FindAll(lines).ToList();
        var rows = tables.SelectMany(x => Enumerable.Range(x.FirstLine, x.LineCount)).ToHashSet();

        // Not in an embedded note (depth above 0): its tables are another file's.
        var headings = depth == 0
            ? tables.Take(LastTableMark - FirstTableMark + 1).Select((x, i) => (x.FirstLine, Table: i)).ToDictionary(x => x.FirstLine, x => x.Table)
            : [];
        for (var number = 0; number < lines.Length; number++)
        {
            var line = lines[number];
            var trimmed = line.TrimStart();
            if (!inFence)
            {
                if (trimmed.Length == 0)
                {
                    blanks++;
                    output.Add(line);
                    continue;
                }

                // Markdown makes one gap of any number of blank lines; the others are kept as empty lines. Not before an
                // indented line or a numbered item, which belong to what is above.
                if (started && blanks > 1 && !char.IsWhiteSpace(line[0]) && !LaterNumber().IsMatch(line))
                {
                    for (var extra = 1; extra < blanks; extra++)
                        output.AddRange([Spacer, string.Empty]);
                }

                blanks = 0;
                started = true;
            }

            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                output.Add(line);
                continue;
            }

            // Code is shown as written, so leave anything inside a fence alone.
            if (inFence)
            {
                output.Add(line);
                continue;
            }

            // HTML typed in the note (a table, a heading, a "div") is drawn as the Markdown it stands for. Done a block at a time,
            // and the line numbers kept as they are in the note, which a clicked checklist box or table is found by.
            if (HtmlInNotes.BlockEnd(lines, number) is { } last)
            {
                AddHtmlBlock(output, HtmlInNotes.BlockToMarkdown(lines, number, last), context.Export);
                number = last;
                blanks = 0;
                continue;
            }

            if (line.Contains('<'))
                line = OutsideCode(line, HtmlInNotes.Inline);

            // Each "<br>" on a line of its own is an empty line.
            if (BreakLine().Match(line) is { Success: true } breaks)
            {
                var quote = breaks.Groups[1].Value;
                output.Add(quote.TrimEnd());
                for (var i = BreakStart().Count(line); i > 0; i--)
                    output.AddRange([quote + Spacer, quote.TrimEnd()]);
                continue;
            }

            if (context.Links is not null && EmbedLine().Match(line) is { Success: true } embed)
            {
                output.AddRange(Embed(embed.Groups[1].Value, sourceFolder, context, depth));
                continue;
            }

            if (elsewhere)
                line = AnyLink().Replace(line, m => RewriteLink(m, sourceFolder, context.HostFolder));

            if (context.Links is not null && line.Contains("[[", StringComparison.Ordinal))
                line = OutsideCode(line, part => WikiLink().Replace(part, m => Wiki(m, sourceFolder, context)));

            // After the links, which have a bar of their own in "[[Note\|text]]".
            if (!context.Export && rows.Contains(number))
                line = EscapedBar().Replace(line, "$1" + CellBar);

            if (!context.Export && headings.TryGetValue(number, out var table))
                line = MarkTable(line, (char)(FirstTableMark + table));

            // The box is a link, so it can be clicked. Not in an embedded note (depth above 0): its lines are another file's.
            line = TaskItem().Replace(line, m =>
            {
                var box = m.Groups[2].Value == " " ? "□" : "▣";
                return m.Groups[1].Value + (depth == 0 && !context.Export ? $"[{box}]({TaskLinkPrefix}{number})" : box);
            });
            if (context.Export)
            {
                output.Add(LinkBareAddresses(line));
                continue;
            }

            line = EscapedImageLink().Replace(line, UnescapeLocalImage);
            line = LinkBareAddresses(line);
            AddStartingWithBreak(output, line);
        }

        return output;
    }

    /// <summary>
    /// Adds what an HTML block came to as Markdown, set apart from what is above and below. As for any table, a bar inside a
    /// cell is hidden from the viewer's renderer; a checklist box is drawn but can't be clicked, as it isn't a line of the note.
    /// </summary>
    private static void AddHtmlBlock(List<string> output, List<string> markdown, bool export)
    {
        if (markdown.Count == 0)
            return;

        if (output.Count > 0 && output[^1].Length > 0)
            output.Add(string.Empty);

        foreach (var written in markdown)
        {
            var line = TaskItem().Replace(written, m => m.Groups[1].Value + (m.Groups[2].Value == " " ? "□" : "▣"));
            line = LinkBareAddresses(line);
            output.Add(export ? line : EscapedBar().Replace(line, "$1" + CellBar));
        }

        output.Add(string.Empty);
    }

    /// <summary>Puts the mark in front of what is in a heading row's first cell, after any quote marks, bar and spaces.</summary>
    private static string MarkTable(string line, char mark)
    {
        var at = 0;
        while (at < line.Length && line[at] is ' ' or '\t' or '>')
            at++;

        if (at < line.Length && line[at] == '|')
        {
            at++;
            while (at < line.Length && line[at] is ' ' or '\t')
                at++;
        }

        return line.Insert(at, mark.ToString());
    }

    /// <summary>
    /// Adds a line, seeing to one that begins with "&lt;br&gt;". In the middle of a paragraph it is joined to the line before,
    /// which means the same. A spacer is kept out of a paragraph's text where it can be: it stops the selection being shaded.
    /// </summary>
    private static void AddStartingWithBreak(List<string> output, string line)
    {
        if (LeadingBreak().Match(line) is not { Success: true } start)
        {
            output.Add(line);
            return;
        }

        var marks = start.Groups[1].Value;
        var before = output.Count > 0 ? output[^1].TrimStart(' ', '>') : string.Empty;
        var isListItem = marks.AsSpan().ContainsAnyExcept(' ', '\t', '>');
        var isParagraph = before.Length > 0 && before[0] is not ('#' or '|' or '`' or '~') && before.AsSpan().ContainsAnyExcept("-*_= " + Spacer);

        var rest = line[marks.Length..];
        if (isListItem)
        {
            output.Add(marks + Spacer + rest);
        }
        else if (isParagraph)
        {
            output[^1] += rest;
        }
        else
        {
            // At the start of a paragraph each one is an empty line of its own, then comes the text.
            var breaks = LeadingBreaks().Match(rest).Value;
            for (var i = BreakStart().Count(breaks); i > 0; i--)
                output.AddRange([marks.TrimEnd(), marks + Spacer]);
            output.AddRange([marks.TrimEnd(), marks + rest[breaks.Length..]]);
        }
    }

    /// <summary>
    /// Turns a web address typed as plain text into a link, so it can be clicked. Anything already a link, or in code, or an
    /// HTML tag, is left as it is. The note itself is never changed, only what is drawn.
    /// </summary>
    private static string LinkBareAddresses(string line)
    {
        if (!line.Contains("http", StringComparison.OrdinalIgnoreCase) && !line.Contains("www.", StringComparison.OrdinalIgnoreCase))
            return line;

        var result = new StringBuilder();
        var at = 0;
        foreach (Match keep in LeaveAlone().Matches(line))
        {
            // "<https://example.com>" is Markdown's own way to write an address, but the renderer shows it as typed, brackets and all.
            var asWritten = keep.Value.Length > 2 && keep.Value[0] == '<' && AngleAddress().IsMatch(keep.Value[1..^1]) ? AddressLink(keep.Value[1..^1]) : keep.Value;
            result.Append(LinkAddresses(line[at..keep.Index])).Append(asWritten);
            at = keep.Index + keep.Length;
        }

        return result.Append(LinkAddresses(line[at..])).ToString();
    }

    private static string LinkAddresses(string text) =>
        text.Length == 0 ? text : BareAddress().Replace(text, m =>
        {
            var address = TrimAddress(m.Value);
            var rest = m.Value[address.Length..];
            if ((address.Length < 8 && !address.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) || address.AsSpan().ContainsAny('[', ']'))
                return m.Value;

            return AddressLink(address) + rest;
        });

    /// <summary>"[address](target)". A "www." address opens as https, and brackets in the target are escaped so they can't end the link early.</summary>
    private static string AddressLink(string address)
    {
        // An asterisk would turn the text between two of them into emphasis; "%2A" is the same address.
        address = address.Replace("*", "%2A");
        var target = address.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + address : address;
        return $"[{address}]({target.Replace("(", "%28").Replace(")", "%29")})";
    }

    /// <summary>The address without the punctuation that ends a sentence or closes a bracket around it.</summary>
    private static string TrimAddress(string address)
    {
        while (address.Length > 0)
        {
            var last = address[^1];
            if (last is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '"' or '*' or '_')
                address = address[..^1];
            else if (last == ')' && address.Count(c => c == ')') > address.Count(c => c == '('))
                address = address[..^1];
            else if (last == ']' && address.Count(c => c == ']') > address.Count(c => c == '['))
                address = address[..^1];
            else
                break;
        }

        return address;
    }

    private static string OutsideCode(string line, Func<string, string> change)
    {
        if (!line.Contains('`'))
            return change(line);

        var result = new StringBuilder();
        var at = 0;
        foreach (Match code in CodeSpan().Matches(line))
        {
            result.Append(change(line[at..code.Index])).Append(code.Value);
            at = code.Index + code.Length;
        }

        return result.Append(change(line[at..])).ToString();
    }

    private static bool SamePlace(string a, string b) =>
        string.Equals(a.Replace('\\', '/').Trim('/'), b.Replace('\\', '/').Trim('/'), StringComparison.OrdinalIgnoreCase);

    // The folder everything is worked out in. Only the relation between places matters, so any folder will do.
    private static readonly string Anchor = Path.GetFullPath("jot-project");

    /// <summary>A link to a project file as it is written in the open note, which is in <paramref name="hostFolder"/>: relative to it, and escaped.</summary>
    private static string LinkTo(string projectRelativePath, string hostFolder)
    {
        var relative = Path.GetRelativePath(Path.Combine(Anchor, hostFolder), Path.Combine(Anchor, projectRelativePath));
        return string.Join('/', relative.Split(['\\', '/']).Select(x => x is ".." or "." ? x : Uri.EscapeDataString(x)));
    }

    /// <summary>A link inside an embedded note, which is relative to that note, made relative to the note it is shown in.</summary>
    private static string RewriteLink(Match m, string sourceFolder, string hostFolder)
    {
        var target = m.Groups[2].Value;
        if (target.StartsWith('#') || target.StartsWith('/') || target.Contains(':') || target.StartsWith("\\", StringComparison.Ordinal))
            return m.Value;

        var place = target.IndexOfAny(['#', '?']);
        var path = place < 0 ? target : target[..place];
        var rest = place < 0 ? string.Empty : target[place..];
        if (path.Length == 0)
            return m.Value;

        var inProject = Path.GetRelativePath(Anchor, Path.GetFullPath(Uri.UnescapeDataString(path), Path.Combine(Anchor, sourceFolder)));
        return m.Groups[1].Value + LinkTo(inProject, hostFolder) + rest + m.Groups[3].Value;
    }

    // The renderer doesn't undo backslash escapes, so brackets in a title, which would end the link text, become parentheses.
    private static string EscapeText(string text) => text.Replace('[', '(').Replace(']', ')');

    /// <summary>Turns "[[Note]]" into a link to the note, and "![[picture.png]]" into the picture.</summary>
    private static string Wiki(Match m, string sourceFolder, Context context)
    {
        var (name, heading, label) = context.Links!.Split(m.Groups[2].Value, sourceFolder);
        var shows = m.Groups[1].Length > 0;
        if (name.Length == 0 && heading is not null)
            return m.Value;

        if (context.Links!.Find(name, sourceFolder) is not { } target)
            return $"*{EscapeText(name.Length > 0 ? name : m.Groups[2].Value)} (no such note)*";

        var link = LinkTo(target.RelativePath, context.HostFolder);
        var text = label ?? (heading is null ? target.Title : $"{target.Title} › {heading}");
        return shows && target.Kind == FileKind.Image
            ? $"![{EscapeText(label ?? target.Title)}]({link})"
            : $"[{EscapeText(text)}]({link})";
    }

    /// <summary>The lines that show what "![[Note]]" names where it stands: the note framed with a link to it, or a picture, or a link to any other file.</summary>
    private static List<string> Embed(string inner, string sourceFolder, Context context, int depth)
    {
        var (name, heading, label) = context.Links!.Split(inner, sourceFolder);
        if (context.Links!.Find(name, sourceFolder) is not { } target)
            return ["", $"> *There is no note or file called \"{name}\" in this project.*", ""];

        var link = LinkTo(target.RelativePath, context.HostFolder);
        switch (target.Kind)
        {
            case FileKind.Image:
                return ["", $"![{EscapeText(label ?? target.Title)}]({link})", ""];

            case FileKind.Note:
                break;

            default:
                var what = target.Kind switch { FileKind.Pdf => "PDF", FileKind.Spreadsheet => "Workbook", FileKind.Html => "Web page", _ => "File" };
                return ["", $"> {what}: [{EscapeText(target.Title)}]({link})", ""];
        }

        var title = heading is null ? target.Title : $"{target.Title} › {heading}";
        var header = $"> [{EscapeText(title)}]({link})";

        // A note that is already being shown is only linked to, which also stops two notes that embed each other going round forever.
        if (depth >= MaxEmbedDepth || context.Open.Contains(target.RelativePath))
            return ["", header, ""];

        var text = context.Links.Read(target);
        if (text is null)
            return ["", header, ">", "> *Jot couldn't read this note.*", ""];

        var body = heading is null ? WithoutTitle(text) : Section(text, heading);
        if (body is null)
            return ["", header, ">", $"> *There is no heading \"{heading}\" in this note.*", ""];

        context.Open.Add(target.RelativePath);
        var shown = Render(body, Path.GetDirectoryName(target.RelativePath) ?? string.Empty, context, depth + 1);
        context.Open.Remove(target.RelativePath);

        var result = new List<string> { "", header, ">" };
        result.AddRange(shown.Select(x => x.Length == 0 ? ">" : "> " + x));
        result.Add(string.Empty);
        return result;
    }

    /// <summary>A note without its first heading, which the frame already shows.</summary>
    private static string WithoutTitle(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var first = lines.FindIndex(x => x.Trim().Length > 0);
        if (first >= 0 && Heading().Match(lines[first]) is { Success: true } h && h.Groups[1].Length == 1)
            lines.RemoveRange(0, first + 1);

        return string.Join('\n', lines).Trim('\n');
    }

    /// <summary>The part of a note under a heading, up to the next heading as big or bigger, or null when it has no such heading.</summary>
    private static string? Section(string text, string heading)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var inFence = false;
        var start = -1;
        var level = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence || Heading().Match(lines[i]) is not { Success: true } h)
                continue;

            if (start < 0)
            {
                if (h.Groups[2].Value.Equals(heading, StringComparison.CurrentCultureIgnoreCase))
                {
                    start = i + 1;
                    level = h.Groups[1].Length;
                }
            }
            else if (h.Groups[1].Length <= level)
            {
                return string.Join('\n', lines[start..i]).Trim('\n');
            }
        }

        return start < 0 ? null : string.Join('\n', lines[start..]).Trim('\n');
    }
}
