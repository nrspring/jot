namespace Jot.Tests;

public class ExportTests
{
    // Exporting: Markdown to a page.
    [Fact]
    public void Markdown_to_a_page()
    {
        static string Page(string markdown) => NoteHtml.Body(markdown, "", "").Trim();

        Equal("highlight", "<p><mark>this</mark></p>", Page("==this=="));
        Equal("a break", "<p>a<br />\nb</p>", Page("a<br>b"));
        Equal("a break in code is as typed", "<p><code>&lt;br&gt;</code></p>", Page("`<br>`"));
        Equal("other HTML is as typed", "<p>&lt;script&gt;x&lt;/script&gt;</p>", Page("<script>x</script>"));
        Equal("a web link stays", "<p><a href=\"https://example.com\">w</a></p>", Page("[w](https://example.com)"));
        Equal("a script link doesn't", "<p>w</p>", Page("[w](javascript:alert%281%29)"));
        Equal("nor one to another note", "<p><em>w</em></p>", Page("[*w*](other.md)"));
        Equal("a bar in a cell", true, Page("| a |\n|---|\n| x \\| y |").Contains("<td>x | y</td>"));

        var pictures = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            var inside = Path.Combine(pictures, "project");
            Directory.CreateDirectory(Path.Combine(inside, "My Note.assets"));
            File.WriteAllBytes(Path.Combine(inside, "My Note.assets", "a.png"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(pictures, "outside.png"), [1, 2, 3]);

            Equal("a picture goes into the page", "<p><img src=\"data:image/png;base64,AQID\" alt=\"a\" /></p>", NoteHtml.Body("![a](My%20Note.assets/a.png)", inside, inside).Trim());
            Equal("not one outside the project", "<p>o</p>", NoteHtml.Body("![o](../outside.png)", inside, inside).Trim());
        }
        finally
        {
            Directory.Delete(pictures, recursive: true);
        }
    }

    // Exporting part of a table.
    [Fact]
    public void Part_of_a_table()
    {
        var quoted = Read("> | a | b | c |\n> |:--|--:|---|\n> | 1 | 2 | 3 |\n> | 4 | x \\| y | 6 |\n> | 7 | 8 | 9 |");
        Equal("a block of cells keeps its headings", "a,b;1,2;4,x | y", Cells(quoted.Part([1, 2], [0, 1])));
        Equal("columns apart, in the table's order", "a,c;1,3;4,6;7,9", Cells(quoted.Part([3, 0, 2, 1], [2, 0])));
        Equal("rows apart", "a,b,c;1,2,3;7,8,9", Cells(quoted.Part([3, 1], [0, 1, 2])));
        Equal("the headings alone", "b", Cells(quoted.Part([0], [1])));
        Equal("alignment goes with its column", ColumnAlignment.Right, quoted.Part([1], [1]).Alignment(0));
        Equal("out of any quote", "| a   |\n| :-- |\n| 1   |", Write(quoted.Part([1], [0])));
        Equal("one column makes a table", true, Page(Write(quoted.Part([2], [1]))).Contains("<td style=\"text-align: right;\">x | y</td>"));
        Equal("and so does an empty cell on its own", true, Page(Write(Read("| a | b |\n|---|---|\n| 1 |  |").Part([1], [1]))).Contains("<td></td>"));
        Equal("the table it came from is left", 4, quoted.RowCount);
    }

    // Exporting: HTML on the Windows clipboard.
    [Fact]
    public void HTML_on_the_Windows_clipboard()
    {
        var clip = ClipboardHtml.ForWindows(NoteHtml.Page("<p>café – naïve</p>", "été"));
        var header = System.Text.Encoding.ASCII.GetString(clip, 0, 105);
        int Offset(string name) => int.Parse(header.AsSpan(header.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1, 10));
        string Between(string from, string to) => System.Text.Encoding.UTF8.GetString(clip, Offset(from), Offset(to) - Offset(from));

        Equal("the part pasted, counted in bytes", "<p>café – naïve</p>", Between("StartFragment", "EndFragment").Trim());
        Equal("the page starts after the header", true, Between("StartHTML", "EndHTML").StartsWith("<!DOCTYPE html>"));
        Equal("and runs to the end", clip.Length, Offset("EndHTML"));
    }

    // Exporting the selection of the formatted view.
    [Fact]
    public void Selection_of_the_formatted_view()
    {
        static string Part(string markdown, string before, string selected) => HtmlSelection.Keep(NoteHtml.Body(markdown, "", ""), before, selected).Replace("\n", "");

        const string long_ = "# Title\n\nOne **two** three.\n\n- first\n- second\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\nEnd.";
        Equal("words, with their style", "<p><strong>wo</strong> thr</p>", Part(long_, "Title\nOne t", "wo thr"));
        Equal("the one that was selected of two the same", "<p>b <em>x</em></p>", Part("a *x*\n\nb *x*", "a x\n", "b x"));
        Equal("a list item", "<ul><li>second</li></ul>", Part(long_, "Title\nOne two three.\nfirst\n", "second"));
        Equal("a numbered list carries on", "<ol start=\"2\"><li>b</li></ol>", Part("1. a\n2. b", "a\n", "b"));
        Equal("a table row brings the headings", "<table><thead><tr><th>a</th><th>b</th></tr></thead><tbody><tr><td>3</td><td>4</td></tr></tbody></table>",
            Part(long_, "Title\nOne two three.\nfirst\nsecond\na\nb\n1\n2\n", "3"));
        Equal("an empty cell stays a cell", true, Part("| a | b |\n|---|---|\n| 1 |  |", "a\nb\n", "1").Contains("<td></td>"));
        Equal("all of it", NoteHtml.Body(long_, "", "").Replace("\n", "").Trim(), Part(long_, "", "Title One two three. first second a b 1 2 3 4 End."));
        Equal("nothing", "", Part(long_, "", " "));
    }

    // Exporting the selection of the editor.
    [Fact]
    public void Selection_of_the_editor()
    {
        static string Chosen(string text, string from, string to)
        {
            var start = text.IndexOf(from, StringComparison.Ordinal);
            return MarkdownSelection.Of(text, start, text.IndexOf(to, start, StringComparison.Ordinal) + to.Length - start);
        }

        const string source = "## Head\n\nsome words here\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\n```\ncode one\ncode two\n```";
        Equal("words in a line", "words", Chosen(source, "words", "words"));
        Equal("a heading keeps its marks", "## Head", Chosen(source, "Head", "Head"));
        Equal("whole lines", "## Head\n\nsome words here", Chosen(source, "ead", "some"));
        Equal("a table row brings the headings", "| a | b |\n|---|---|\n| 3 | 4 |", Chosen(source, "3", "4"));
        Equal("headings alone are still a table", "| a | b |\n|---|---|", Chosen(source, "| a", "b |"));
        Equal("code stays code", "```\ncode two\n```", Chosen(source, "code two", "two"));
        Equal("windows line ends", "| a |\n|---|\n| 2 |", Chosen("| a |\r\n|---|\r\n| 1 |\r\n| 2 |", "2", "2"));
    }
}
