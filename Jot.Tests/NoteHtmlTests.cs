namespace Jot.Tests;

public class NoteHtmlTests
{
    [Theory]
    [InlineData("# One", "<h1>One</h1>")]
    [InlineData("###### Six", "<h6>Six</h6>")]
    [InlineData("plain words", "<p>plain words</p>")]
    [InlineData("**bold** and *slanted*", "<p><strong>bold</strong> and <em>slanted</em></p>")]
    [InlineData("~~gone~~", "<p><del>gone</del></p>")]
    [InlineData("==marked==", "<p><mark>marked</mark></p>")]
    [InlineData("`code`", "<p><code>code</code></p>")]
    [InlineData("---", "<hr />")]
    [InlineData("> quoted", "<blockquote>\n<p>quoted</p>\n</blockquote>")]
    [InlineData("- a\n- b", "<ul>\n<li>a</li>\n<li>b</li>\n</ul>")]
    [InlineData("1. a\n2. b", "<ol>\n<li>a</li>\n<li>b</li>\n</ol>")]
    [InlineData("```\ncode\n```", "<pre><code>code\n</code></pre>")]
    [InlineData("```csharp\nvar x;\n```", "<pre><code class=\"language-csharp\">var x;\n</code></pre>")]
    public void Markdown_becomes_the_matching_html(string markdown, string html) =>
        Assert.Equal(html, Page(markdown));

    [Fact]
    public void An_empty_note_is_an_empty_body() =>
        Assert.Equal(string.Empty, Page(""));

    [Theory]
    [InlineData("<b>x</b>", "&lt;b&gt;x&lt;/b&gt;")]
    [InlineData("<img src=x onerror=alert(1)>", "&lt;img src=x onerror=alert(1)&gt;")]
    [InlineData("a & b", "a &amp; b")]
    [InlineData("1 < 2 > 0", "1 &lt; 2 &gt; 0")]
    public void Html_typed_in_a_note_is_shown_as_typed_and_never_run(string markdown, string shown) =>
        Assert.Contains(shown, Page(markdown));

    [Theory]
    [InlineData("a<br>b")]
    [InlineData("a<BR>b")]
    [InlineData("a<br/>b")]
    [InlineData("a<br />b")]
    [InlineData("a<br   />b")]
    public void A_line_break_tag_is_the_one_html_that_works(string markdown) =>
        Assert.Equal("<p>a<br />\nb</p>", Page(markdown));

    [Theory]
    [InlineData("[w](https://example.com)", "<p><a href=\"https://example.com\">w</a></p>")]
    [InlineData("[w](http://example.com)", "<p><a href=\"http://example.com\">w</a></p>")]
    [InlineData("[w](HTTPS://EXAMPLE.COM)", "<p><a href=\"HTTPS://EXAMPLE.COM\">w</a></p>")]
    [InlineData("[w](mailto:me@example.com)", "<p><a href=\"mailto:me@example.com\">w</a></p>")]
    [InlineData("<https://example.com>", "<p><a href=\"https://example.com\">https://example.com</a></p>")]
    public void Web_and_mail_links_stay_links(string markdown, string html) =>
        Assert.Equal(html, Page(markdown));

    [Theory]
    [InlineData("[w](javascript:alert%281%29)", "<p>w</p>")]
    [InlineData("[w](file:///C:/secret.txt)", "<p>w</p>")]
    [InlineData("[w](other.md)", "<p>w</p>")]
    [InlineData("[w](../up/other.md#part)", "<p>w</p>")]
    [InlineData("[w](ftp://example.com)", "<p>w</p>")]
    [InlineData("[**w**](data:text/html,x)", "<p><strong>w</strong></p>")]
    public void Any_other_link_is_dropped_leaving_its_words(string markdown, string html) =>
        Assert.Equal(html, Page(markdown));

    [Fact]
    public void An_autolink_to_a_file_is_shown_as_text()
    {
        Assert.Equal("<p>file:///C:/x.txt</p>", Page("<file:///C:/x.txt>"));
    }

    [Fact]
    public void A_table_has_headings_and_cells_and_alignment()
    {
        var html = Page("| a | b |\n|:--|--:|\n| 1 | 2 |");

        Assert.Contains("<th style=\"text-align: right;\">b</th>", html);
        Assert.Contains("<th style=\"text-align: left;\">a</th>", html);
        Assert.Contains("<td style=\"text-align: left;\">1</td>", html);
        Assert.Contains("<td style=\"text-align: right;\">2</td>", html);
    }

    [Fact]
    public void Characters_a_page_cannot_hold_are_dropped()
    {
        Assert.Equal("<p>ab</p>", Page("a\u0001\u0002b"));
        Assert.Equal("<p>a😀b</p>", Page("a😀b"));
    }

    [Fact]
    public void A_picture_from_the_web_stays_as_it_is()
    {
        Assert.Equal("<p><img src=\"https://example.com/a.png\" alt=\"a\" /></p>", Page("![a](https://example.com/a.png)"));
    }

    [Fact]
    public void A_picture_already_in_the_text_stays()
    {
        Assert.Contains("data:image/png;base64,AQID", Page("![a](data:image/png;base64,AQID)"));
    }

    [Fact]
    public void A_picture_is_put_in_the_page_by_its_kind()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("note.assets/a.png", [1, 2, 3]);
        project.PutBytes("note.assets/b.JPG", [1, 2, 3]);
        project.PutBytes("note.assets/c.jpeg", [1, 2, 3]);
        project.PutBytes("note.assets/d.gif", [1, 2, 3]);
        project.PutBytes("note.assets/e.webp", [1, 2, 3]);
        project.PutBytes("note.assets/f.bmp", [1, 2, 3]);
        project.PutBytes("note.assets/g.svg", [1, 2, 3]);
        project.PutBytes("note.assets/h.txt", [1, 2, 3]);

        string Body(string name) => NoteHtml.Body($"![x](note.assets/{name})", project.Path, project.Path).Trim();

        Assert.StartsWith("<p><img src=\"data:image/png;base64,AQID\"", Body("a.png"));
        Assert.StartsWith("<p><img src=\"data:image/jpeg;base64,AQID\"", Body("b.JPG"));
        Assert.StartsWith("<p><img src=\"data:image/jpeg;base64,AQID\"", Body("c.jpeg"));
        Assert.StartsWith("<p><img src=\"data:image/gif;base64,AQID\"", Body("d.gif"));
        Assert.StartsWith("<p><img src=\"data:image/webp;base64,AQID\"", Body("e.webp"));
        Assert.StartsWith("<p><img src=\"data:image/bmp;base64,AQID\"", Body("f.bmp"));
        Assert.Equal("<p>x</p>", Body("g.svg"));
        Assert.Equal("<p>x</p>", Body("h.txt"));
    }

    [Fact]
    public void A_picture_with_spaces_and_a_heading_mark_in_its_link_is_found()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("My Note.assets/a b.png", [1, 2, 3]);

        var html = NoteHtml.Body("![x](My%20Note.assets/a%20b.png#top)", project.Path, project.Path);

        Assert.Contains("data:image/png;base64,AQID", html);
    }

    [Fact]
    public void A_picture_that_is_missing_or_outside_the_project_is_left_as_its_words()
    {
        using var parent = new Check.TempFolder();
        var project = Directory.CreateDirectory(parent.Full("project")).FullName;
        parent.PutBytes("outside.png", [1, 2, 3]);

        Assert.Equal("<p>gone</p>", NoteHtml.Body("![gone](nothing.png)", project, project).Trim());
        Assert.Equal("<p>out</p>", NoteHtml.Body("![out](../outside.png)", project, project).Trim());
        Assert.Equal("<p>abs</p>", NoteHtml.Body($"![abs]({parent.Full("outside.png").Replace('\\', '/')})", project, project).Trim());
    }

    [Fact]
    public void A_picture_with_no_note_folder_is_left_as_its_words()
    {
        Assert.Equal("<p>x</p>", Page("![x](a.png)"));
    }

    // ----- The whole page -----

    [Fact]
    public void A_page_wraps_the_body_in_main_with_its_title()
    {
        var page = NoteHtml.Page("<p>hello</p>", "My title");

        Assert.StartsWith("<!DOCTYPE html>", page);
        Assert.Contains("<title>My title</title>", page);
        Assert.Contains("<main>\n<p>hello</p>\n</main>", page.Replace("\r\n", "\n"));
        Assert.Contains("<meta charset=\"utf-8\">", page);
    }

    [Fact]
    public void The_title_of_a_page_cannot_break_out_of_it()
    {
        var page = NoteHtml.Page("<p>x</p>", "</title><script>alert(1)</script>");

        Assert.DoesNotContain("<script>", page);
        Assert.Contains("&lt;/title&gt;&lt;script&gt;", page);
    }

    [Fact]
    public void A_page_says_it_may_load_no_script_and_nothing_but_pictures()
    {
        var page = NoteHtml.Page("<p>x</p>", "T");

        Assert.Contains("Content-Security-Policy", page);
        Assert.Contains("default-src 'none'", page);
        Assert.Contains("img-src data: http: https:", page);
    }

    [Fact]
    public void A_fitted_page_is_marked_so()
    {
        Assert.Contains("<html class=\"fit\">", NoteHtml.Page("<p>x</p>", "T", fit: true));
        Assert.Contains("<html>", NoteHtml.Page("<p>x</p>", "T"));
        Assert.DoesNotContain("class=\"fit\">\n<head>", NoteHtml.Page("<p>x</p>", "T").Replace("\r\n", "\n"));
    }

    [Fact]
    public void Blank_lines_at_the_end_of_a_body_are_not_carried_into_the_page()
    {
        var page = NoteHtml.Page("<p>x</p>\n\n\n", "T").Replace("\r\n", "\n");

        Assert.Contains("<p>x</p>\n</main>", page);
    }

    // ----- The clipboard -----

    [Theory]
    [InlineData("<p>plain</p>")]
    [InlineData("<p>café – naïve 日本語 😀</p>")]
    public void The_clipboard_header_counts_bytes_not_characters(string body)
    {
        var bytes = ClipboardHtml.ForWindows(NoteHtml.Page(body, "été"));
        var text = Encoding.UTF8.GetString(bytes);

        int Offset(string name) => int.Parse(text.AsSpan(text.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1, 10));

        var fragment = Encoding.UTF8.GetString(bytes, Offset("StartFragment"), Offset("EndFragment") - Offset("StartFragment"));
        Assert.Equal(body, fragment.Trim());
        Assert.Equal(bytes.Length, Offset("EndHTML"));
        Assert.StartsWith("<!DOCTYPE html>", Encoding.UTF8.GetString(bytes, Offset("StartHTML"), 15));
    }

    [Fact]
    public void The_clipboard_header_is_the_same_length_whatever_the_numbers()
    {
        var small = ClipboardHtml.ForWindows(NoteHtml.Page("<p>a</p>", "t"));
        var big = ClipboardHtml.ForWindows(NoteHtml.Page("<p>" + new string('a', 50_000) + "</p>", "t"));

        int HeaderLength(byte[] bytes) => Encoding.ASCII.GetString(bytes).IndexOf("<!DOCTYPE", StringComparison.Ordinal);

        Assert.Equal(HeaderLength(small), HeaderLength(big));
        Assert.StartsWith("Version:0.9\r\n", Encoding.ASCII.GetString(small));
    }

    [Fact]
    public void The_clipboard_marks_the_part_to_paste()
    {
        var text = Encoding.UTF8.GetString(ClipboardHtml.ForWindows(NoteHtml.Page("<p>x</p>", "t")));

        Assert.Contains("<main><!--StartFragment-->", text.Replace("\r\n", "\n").Replace("<main>\n", "<main>"));
        Assert.Contains("<!--EndFragment-->", text);
    }

    // ----- Selecting in the editor -----

    [Fact]
    public void Nothing_selected_is_nothing()
    {
        Assert.Equal("", MarkdownSelection.Of("some text", 3, 0));
        Assert.Equal("", MarkdownSelection.Of("", 0, 0));
    }

    [Fact]
    public void A_selection_past_the_end_is_kept_to_the_text()
    {
        Assert.Equal("text", MarkdownSelection.Of("some text", 5, 500));
        // The start is brought into the text first, and the length counts from there.
        Assert.Equal("some", MarkdownSelection.Of("some text", -10, 4));
        Assert.Equal("some text", MarkdownSelection.Of("some text", -10, 14));
        Assert.Equal("", MarkdownSelection.Of("some text", 500, 3));
    }

    [Fact]
    public void A_selection_of_whole_lines_ending_at_the_start_of_the_next_does_not_take_it()
    {
        Assert.Equal("one\ntwo", MarkdownSelection.Of("one\ntwo\nthree", 0, 8));
    }

    [Fact]
    public void A_selection_over_several_lines_takes_the_whole_lines()
    {
        Assert.Equal("first line\nsecond line", MarkdownSelection.Of("first line\nsecond line\nthird line", 3, 15));
    }

    [Fact]
    public void A_selection_in_a_list_item_that_is_all_its_words_keeps_its_mark()
    {
        Assert.Equal("- item", MarkdownSelection.Of("- item\n- other", 2, 4));
    }
}
