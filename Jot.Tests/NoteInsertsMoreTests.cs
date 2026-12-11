namespace Jot.Tests;

public class NoteInsertsMoreTests
{
    // ----- Web and mail addresses -----

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("HTTP://EXAMPLE.COM", true)]
    [InlineData("  https://example.com/a?b=1&c=2#top  ", true)]
    [InlineData("mailto:me@example.com", true)]
    [InlineData("www.example.com", true)]
    [InlineData("WWW.example.com", true)]
    [InlineData("someone@example.com", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("example.com", false)]
    [InlineData("Kitchen plan", false)]
    [InlineData("https://example.com with words", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("file.pdf", false)]
    public void An_address_is_a_web_or_mail_address_only_when_it_says_so(string typed, bool expected) =>
        Assert.Equal(expected, NoteInserts.IsWebAddress(typed));

    [Theory]
    [InlineData("https://example.com", "", "https://example.com")]
    [InlineData("https://example.com", null, "https://example.com")]
    [InlineData("  https://example.com  ", "   ", "https://example.com")]
    [InlineData("http://example.com", "", "http://example.com")]
    [InlineData("www.example.com", "", "www.example.com")]
    [InlineData("https://example.com", "the site", "[the site](https://example.com)")]
    [InlineData("www.example.com", "the site", "[the site](https://www.example.com)")]
    [InlineData("someone@example.com", "write", "[write](mailto:someone@example.com)")]
    [InlineData("someone@example.com", "", "[someone@example.com](mailto:someone@example.com)")]
    [InlineData("https://example.com/a_(b)", "x", "[x](https://example.com/a_%28b%29)")]
    [InlineData("https://example.com", "a [b] c", "[a (b) c](https://example.com)")]
    [InlineData("https://example.com", "one\r\ntwo", "[one two](https://example.com)")]
    [InlineData("https://example.com", "  padded  ", "[padded](https://example.com)")]
    public void A_web_link_is_written_the_way_a_note_wants_it(string address, string? words, string expected) =>
        Assert.Equal(expected, NoteInserts.WebLink(address, words));

    // ----- Links between notes -----

    [Theory]
    [InlineData("Plan", "Plan", "[[Plan]]")]
    [InlineData("Plan", "", "[[Plan]]")]
    [InlineData("Plan", null, "[[Plan]]")]
    [InlineData("Plan", "   ", "[[Plan]]")]
    [InlineData("Plan", "the plan", "[[Plan|the plan]]")]
    [InlineData("Plan", "a | b", "[[Plan|a - b]]")]
    [InlineData("Plan", "[b]", "[[Plan|(b)]]")]
    [InlineData("Plan", "two\nlines", "[[Plan|two lines]]")]
    [InlineData("Kitchen/Plan", "Plan", "[[Kitchen/Plan|Plan]]")]
    public void A_link_to_a_note_is_written_with_words_only_when_they_differ(string name, string? words, string expected) =>
        Assert.Equal(expected, NoteInserts.NoteLink(name, words));

    [Theory]
    [InlineData("a [b]")]
    [InlineData("a]b")]
    [InlineData("a|b")]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    public void A_name_a_link_cannot_hold_is_not_linked(string name) =>
        Assert.Null(NoteInserts.NoteLink(name, null));

    [Theory]
    [InlineData("note.md", "quote.pdf", "", "[quote.pdf](quote.pdf)")]
    [InlineData("a/note.md", "a/quote.pdf", "", "[quote.pdf](quote.pdf)")]
    [InlineData("a/note.md", "a/b/c.pdf", "", "[c.pdf](b/c.pdf)")]
    [InlineData("a/b/note.md", "a/c.pdf", "", "[c.pdf](../c.pdf)")]
    [InlineData("a/b/c/note.md", "x.pdf", "", "[x.pdf](../../../x.pdf)")]
    [InlineData("a/note.md", "b/c.pdf", "see", "[see](../b/c.pdf)")]
    [InlineData("A/note.md", "a/x.pdf", "", "[x.pdf](x.pdf)")]
    [InlineData("a\\note.md", "a\\b\\x.pdf", "", "[x.pdf](b/x.pdf)")]
    [InlineData("note.md", "My File (1).pdf", "", "[My File (1).pdf](My%20File%20%281%29.pdf)")]
    [InlineData("a/note.md", "b c/My quote.pdf", "Q", "[Q](../b%20c/My%20quote.pdf)")]
    [InlineData("a/note.md", "a/quote.pdf", "[x]", "[(x)](quote.pdf)")]
    public void A_link_to_a_file_goes_from_the_note_to_the_file(string from, string to, string words, string expected) =>
        Assert.Equal(expected, NoteInserts.FileLink(from, to, words));

    [Fact]
    public void A_link_to_a_file_with_a_hash_or_question_mark_in_its_name_is_escaped()
    {
        Assert.Equal("[a#b?.pdf](a%23b%3F.pdf)", NoteInserts.FileLink("note.md", "a#b?.pdf", ""));
    }

    // ----- Pictures -----

    [Theory]
    [InlineData("a", "x.png", "![a](x.png)")]
    [InlineData("", "x.png", "![](x.png)")]
    [InlineData("a [1] b", "x.png", "![a (1) b](x.png)")]
    [InlineData("one\ntwo", "x.png", "![one two](x.png)")]
    public void A_picture_is_written_with_its_words(string words, string link, string expected) =>
        Assert.Equal(expected, NoteInserts.Picture(words, link));

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, ".png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF }, ".jpg")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x37, 0x61 }, ".gif")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, ".gif")]
    public void A_picture_is_told_by_how_it_begins(byte[] bytes, string extension) =>
        Assert.Equal(extension, NoteInserts.PictureExtension(bytes));

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData(new byte[] { 0xFF, 0xD8 })]
    [InlineData(new byte[] { 0x47, 0x49, 0x46 })]
    [InlineData(new byte[] { 0x42, 0x4D })]
    public void Something_that_only_begins_like_a_picture_is_not_one(byte[] bytes) =>
        Assert.Null(NoteInserts.PictureExtension(bytes));

    [Fact]
    public void A_web_picture_needs_the_whole_riff_header()
    {
        Assert.Equal(".webp", NoteInserts.PictureExtension("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Null(NoteInserts.PictureExtension("RIFF\0\0\0\0WAVEfmt "u8));
        Assert.Null(NoteInserts.PictureExtension("RIFF\0\0\0\0WEB"u8));
    }

    [Fact]
    public void A_bitmap_needs_its_four_zero_bytes()
    {
        var bitmap = new byte[40];
        bitmap[0] = (byte)'B';
        bitmap[1] = (byte)'M';

        Assert.Equal(".bmp", NoteInserts.PictureExtension(bitmap));

        bitmap[7] = 1;
        Assert.Null(NoteInserts.PictureExtension(bitmap));
        Assert.Null(NoteInserts.PictureExtension(bitmap.AsSpan(0, 20)));
    }

    // ----- Checklists -----

    static string Tasks(params string[] lines) => string.Join('\n', NoteInserts.ToggleChecklist(lines));

    [Theory]
    [InlineData("a", "- [ ] a")]
    [InlineData("- a", "- [ ] a")]
    [InlineData("* a", "* [ ] a")]
    [InlineData("+ a", "+ [ ] a")]
    [InlineData("1. a", "1. [ ] a")]
    [InlineData("  - a", "  - [ ] a")]
    [InlineData("\t- a", "\t- [ ] a")]
    [InlineData("> a", "> - [ ] a")]
    [InlineData("> - a", "> - [ ] a")]
    [InlineData("- [ ] a", "- a")]
    [InlineData("- [x] a", "- a")]
    [InlineData("- [X] a", "- a")]
    [InlineData("  * [x] a", "  * a")]
    [InlineData("", "- [ ] ")]
    public void One_line_is_made_a_task_or_taken_back(string line, string expected) =>
        Assert.Equal(expected, Tasks(line));

    [Fact]
    public void Lines_that_are_not_all_tasks_yet_all_become_tasks()
    {
        Assert.Equal("- [ ] a\n- [ ] b\n- [x] c", Tasks("a", "- b", "- [x] c"));
    }

    [Fact]
    public void Lines_that_are_all_tasks_have_their_boxes_taken_off()
    {
        Assert.Equal("- a\n* b\n1. c", Tasks("- [ ] a", "* [x] b", "1. [ ] c"));
    }

    [Fact]
    public void Empty_lines_between_others_are_left_empty()
    {
        Assert.Equal("- [ ] a\n\n- [ ] b", Tasks("a", "", "b"));
        Assert.Equal("- a\n\n- b", Tasks("- [ ] a", "", "- [ ] b"));
    }

    [Fact]
    public void Toggling_twice_gets_back_to_list_items()
    {
        var once = NoteInserts.ToggleChecklist(["first", "second"]);

        Assert.Equal(["- first", "- second"], NoteInserts.ToggleChecklist(once));
    }

    // ----- Highlights -----

    [Theory]
    [InlineData("word", "==word==")]
    [InlineData("two words", "==two words==")]
    [InlineData("  word  ", "  ==word==  ")]
    [InlineData("==word==", "word")]
    [InlineData("- item", "- ==item==")]
    [InlineData("1. item", "1. ==item==")]
    [InlineData("- [ ] task", "- [ ] ==task==")]
    [InlineData("> quoted", "> ==quoted==")]
    [InlineData("- ==item==", "- item")]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    public void Words_are_highlighted_or_the_highlight_taken_off(string text, string expected) =>
        Assert.Equal(expected, NoteInserts.ToggleHighlight(text));

    [Fact]
    public void Several_lines_are_each_highlighted_and_blank_ones_left_alone()
    {
        Assert.Equal("==a==\n\n==b==", NoteInserts.ToggleHighlight("a\n\nb"));
        Assert.Equal("a\n\nb", NoteInserts.ToggleHighlight("==a==\n\n==b=="));
    }

    [Fact]
    public void Windows_line_endings_are_kept()
    {
        Assert.Equal("==a==\r\n==b==", NoteInserts.ToggleHighlight("a\r\nb"));
        Assert.Equal("a\r\nb", NoteInserts.ToggleHighlight("==a==\r\n==b=="));
    }

    [Fact]
    public void A_mix_of_highlighted_and_plain_lines_highlights_the_plain_ones_and_keeps_the_rest()
    {
        Assert.Equal("==a==\n==b==", NoteInserts.ToggleHighlight("==a==\nb"));
    }

    [Fact]
    public void Highlighting_twice_gets_back_to_the_text()
    {
        const string text = "- one\n\n  two  \nthree";

        Assert.Equal(text, NoteInserts.ToggleHighlight(NoteInserts.ToggleHighlight(text)));
    }
}
