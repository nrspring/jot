using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using ColorTextBlock.Avalonia;
using Markdown.Avalonia;
using Markdown.Avalonia.Parsers;
using Markdown.Avalonia.Plugins;

namespace Jot.App.Sections.Project;

/// <summary>
/// Two things notes use that the renderer doesn't know: "==highlighted==" text and "&lt;br&gt;" for a new line. They are
/// taught to the renderer, rather than rewritten in the text, so they work in tables and headings and are left alone in code.
/// </summary>
public sealed partial class NoteInlines : IMdAvPlugin
{
    public void Setup(SetupInfo info)
    {
        info.Register(new Highlight());
        info.Register(new LineBreak());
    }

    /// <summary>Which of the note's tables a heading belongs to, kept on the block of text it was drawn in.</summary>
    public sealed record TableMark(int Table);

    /// <summary>
    /// Sees to what <see cref="NoteMarkdown"/> hid from the renderer in a block of text: draws the bars in a table's cells,
    /// and takes out a table's mark, remembering it on the block. It is done to the text once it is drawn, not by a parser,
    /// which would cut "**bold**" or code with a bar in it into pieces.
    /// </summary>
    public static void ShowHidden(CTextBlock block) => ShowHidden(block, block.Content);

    private static void ShowHidden(CTextBlock block, IEnumerable<CInline> inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is CSpan span)
            {
                ShowHidden(block, span.Content);
                continue;
            }

            if (inline is not CRun { Text: { } text } run)
                continue;

            var shown = text.Replace(NoteMarkdown.CellBar, "|");
            var mark = shown.AsSpan().IndexOfAnyInRange(NoteMarkdown.FirstTableMark, NoteMarkdown.LastTableMark);
            if (mark >= 0)
            {
                block.Tag = new TableMark(shown[mark] - NoteMarkdown.FirstTableMark);
                shown = shown.Remove(mark, 1);
            }

            if (shown == text)
                continue;

            run.Text = shown;

            // New text alone isn't measured or drawn again, but a new size is. Taking the size straight back leaves it as it was.
            run.SetValue(CInline.FontSizeProperty, run.FontSize + 1, BindingPriority.Animation)?.Dispose();
        }
    }

    // Nothing but the "=" pairs is taken: "a == b" has spaces inside them, and the "==" ending a web address's code follows a letter.
    [GeneratedRegex(@"(?<![=\w])==(?=[^\s=])(.+?)(?<=[^\s=])==(?![=\w])")]
    private static partial Regex Highlighted();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex Br();

    private sealed class Highlight() : InlineParser(Highlighted(), "JotHighlight")
    {
        public override IEnumerable<CInline> Convert(string text, Match firstMatch, IMarkdownEngine engine, out int parseTextBegin, out int parseTextEnd)
        {
            parseTextBegin = firstMatch.Index;
            parseTextEnd = firstMatch.Index + firstMatch.Length;

            var span = new CSpan(((Markdown.Avalonia.Markdown)engine).ParseGamutInline(firstMatch.Groups[1].Value));
            if (Application.Current!.TryGetResource("HighlightBrush", null, out var brush))
                span.Background = (Avalonia.Media.IBrush?)brush;

            return [span];
        }
    }

    private sealed class LineBreak() : InlineParser(Br(), "JotLineBreak")
    {
        public override IEnumerable<CInline> Convert(string text, Match firstMatch, IMarkdownEngine engine, out int parseTextBegin, out int parseTextEnd)
        {
            parseTextBegin = firstMatch.Index;
            parseTextEnd = firstMatch.Index + firstMatch.Length;
            return [new CLineBreak()];
        }
    }
}
