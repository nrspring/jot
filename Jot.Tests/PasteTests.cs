namespace Jot.Tests;

public class PasteTests
{
    // Pasting cells into a note.
    [Fact]
    public void Cells_into_a_note()
    {
        static string Pasted(string text, bool fromSpreadsheet) =>
            CopiedCells.Read(text, fromSpreadsheet) is { } rows ? string.Join(';', rows.Select(r => string.Join(',', r))) : "(text)";

        Equal("a spreadsheet's block", "Name,Qty;Nut,2", Pasted("Name\tQty\r\nNut\t2\r\n", true));
        Equal("a spreadsheet's one column", "Name;Nut", Pasted("Name\r\nNut\r\n", true));
        Equal("a spreadsheet's one cell", "Nut", Pasted("Nut\r\n", true));
        Equal("empty ends left off", "a,b;,c", Pasted("a\tb\t\r\n\tc\t\r\n\t\t\r\n", true));
        Equal("an even block from elsewhere", "a,b;c,d", Pasted("a\tb\nc\td", false));
        Equal("one line from elsewhere", "(text)", Pasted("a\tb\n", false));
        Equal("uneven lines from elsewhere", "(text)", Pasted("a\tb\nc\td\te\n", false));
        Equal("indented code", "(text)", Pasted("\tif (x)\n\treturn;\n", false));
        Equal("prose", "(text)", Pasted("one\ntwo\n", false));
        Equal("Excel's formats", true, CopiedCells.IsSpreadsheetFormat("XML Spreadsheet"));
        Equal("other formats", false, CopiedCells.IsSpreadsheetFormat("HTML Format"));

        var made = MarkdownTable.FromCells(CopiedCells.Read("Item\tCost\tNote\r\nNut\t$1,200.50\t\"two\nlines\"\r\nBolt\t\ta|b\r\n", true)!);
        Equal("the table written", "| Item | Cost      | Note         |;| ---- | --------: | ------------ |;| Nut  | $1,200.50 | two<br>lines |;| Bolt |           | a\\|b         |",
            string.Join(';', made.Write()));
    }

    // Pasting formatted text into a note.
    [Fact]
    public void Formatted_text_into_a_note()
    {
        static string Markdown(string html) => HtmlMarkdown.Convert(html) ?? "(text)";

        Equal("headings and emphasis", "## A title\n\nSome **bold** and *slanted* words.",
            Markdown("<h2><b>A title</b></h2>\n<p>Some <b>bold </b>and <em>slanted</em> words.</p>"));
        Equal("bold from styling", "**yes** no", Markdown("<b style=\"font-weight:normal\"><p><span style=\"font-weight:700\">yes</span> no</p></b>"));
        Equal("runs that touch are one", "**ab**", Markdown("<p><b>a</b><b>b</b></p>"));
        Equal("lists in lists", "- one\n  - inner\n- two", Markdown("<ul><li>one<ul><li>inner</li></ul></li><li><p>two</p></li></ul>"));
        Equal("a numbered list from where it was", "3. c\n4. d", Markdown("<ol start=\"3\"><li>c</li><li>d</li></ol>"));
        Equal("Word's lists", "- one\n   1. two",
            Markdown("<p style='mso-list:l0 level1 lfo1'><![if !supportLists]><span style='mso-list:Ignore'>·&nbsp;</span><![endif]>one</p>"
                     + "<p style='mso-list:l0 level2 lfo1'><span style='mso-list:Ignore'>1.&nbsp;</span>two</p>"));
        Equal("a table", "| Material   | Cost   |\n| ---------- | ------ |\n| one<br>two | a \\| b |",
            Markdown("<table><thead><tr><th><p>Material</p></th><th><b>Cost</b></th></tr></thead><tbody><tr><td><div>one</div><div>two</div></td><td>a | b</td></tr></tbody></table>"));
        Equal("a merged cell leaves empty ones", "a,b;wide,;tall,1;,2",
            Cells(Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td colspan=2>wide</td></tr><tr><td rowspan=2>tall</td><td>1</td></tr><tr><td>2</td></tr></table>"))));
        Equal("a column all centered", ColumnAlignment.Center,
            Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td>1</td><td align=center>x</td></tr></table>")).Alignment(1));
        Equal("one centered cell is not the column", ColumnAlignment.None,
            Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td>c</td><td align=center>x</td></tr><tr><td>d</td><td>y</td></tr></table>")).Alignment(1));
        Equal("a table for layout", "**a**\n\nb", Markdown("<table><tr><td><b>a</b></td></tr><tr><td><table><tr><td>b</td></tr></table></td></tr></table>"));
        Equal("links", "[the words](https://example.com/a_%28b%29) https://example.com/_x_ here",
            Markdown("<p><a href=\"https://example.com/a_(b)\">the words</a> <a href=\"https://example.com/_x_\">https://example.com/_x_</a> <a href=\"#top\">here</a></p>"));
        Equal("code", "```csharp\nif (a < b)\n    c *= 2;\n```", Markdown("<pre><code class=\"language-csharp\">if (a &lt; b)\n    c *= 2;\n</code></pre>"));
        Equal("a break in a paragraph", "**a**<br>b", Markdown("<p><br><b>a</b><br>b<br></p>"));
        Equal("marks in the words are escaped", "**x** 5 \\* 3 [1] snake_case", Markdown("<p><b>x</b> 5 * 3 [1] snake_case</p>"));
        Equal("a paragraph starting with a hash", "\u200B# of **days**", Markdown("<p># of <b>days</b></p>"));
        Equal("what isn't shown is left out", "**a**", Markdown("<style>p{}</style><p><b>a</b><span style=\"display: none\">b</span><script>c</script></p>"));
        Equal("nothing to keep", "(text)", Markdown("<p>just</p><p><span style=\"color:red\">words</span></p>"));
        Equal("code from an editor", "(text)", Markdown("<div style=\"white-space: pre;\"><div><span style=\"font-weight: bold\">var</span> x;</div></div>"));
        Equal("the clipboard's header", "<p>café</p>",
            HtmlMarkdown.FromClipboard(ClipboardHtml.ForWindows(NoteHtml.Page("<p>café</p>", "été"))).Trim());
        Equal("a line is not a block", false, HtmlMarkdown.IsBlock("**a** word"));
        Equal("a list item is", true, HtmlMarkdown.IsBlock("- a"));
    }
}
