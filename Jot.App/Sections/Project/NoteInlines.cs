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

    /// <summary>
    /// Draws the bars that were hidden in a table's cells (see <see cref="NoteMarkdown.CellBar"/>). It is done to the text once
    /// it is drawn, not by a parser, which would cut "**bold**" or code with a bar in it into pieces.
    /// </summary>
    public static void ShowCellBars(CTextBlock block) => ShowCellBars(block.Content);

    private static void ShowCellBars(IEnumerable<CInline> inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is CSpan span)
            {
                ShowCellBars(span.Content);
            }
            else if (inline is CRun run && run.Text?.Contains(NoteMarkdown.CellBar, StringComparison.Ordinal) == true)
            {
                run.Text = run.Text.Replace(NoteMarkdown.CellBar, "|");

                // New text alone isn't measured or drawn again, but a new size is. Taking the size straight back leaves it as it was.
                run.SetValue(CInline.FontSizeProperty, run.FontSize + 1, BindingPriority.Animation)?.Dispose();
            }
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
