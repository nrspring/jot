using Avalonia;
using Jot.App.Sections.Project;

namespace Jot.Tests;

public class PageTextTests
{
    /// <summary>Lines of text as a page gives them: characters 10 wide and 20 tall, a line every 30.</summary>
    private static PageText Page(params string[] lines)
    {
        var chars = new List<PageChar>();
        for (var row = 0; row < lines.Length; row++)
        {
            if (row > 0)
            {
                chars.Add(new PageChar('\r', default));
                chars.Add(new PageChar('\n', default));
            }

            for (var column = 0; column < lines[row].Length; column++)
                chars.Add(new PageChar(lines[row][column], lines[row][column] == ' ' ? default : new Rect(column * 10, row * 30, 10, 20)));
        }

        return new PageText(chars);
    }

    [Fact]
    public void A_drag_takes_the_characters_between_its_ends_whichever_way_it_goes()
    {
        var page = Page("walnut worktop");

        var from = page.PositionAt(new Point(1, 10));
        var to = page.PositionAt(new Point(59, 10));

        Assert.Equal("walnut", page.Between(from, to));
        Assert.Equal(0, from);
    }

    [Fact]
    public void Over_two_lines_the_line_break_is_kept()
    {
        var page = Page("oak", "elm");

        Assert.Equal("oak" + Environment.NewLine + "elm", page.Between(0, page.Length));
        Assert.Equal(page.Length, page.PositionAt(new Point(500, 500)));
    }

    [Fact]
    public void A_double_click_takes_a_word_and_a_triple_click_a_line()
    {
        var page = Page("oak and elm.", "ash");

        var (start, end) = page.WordAt(new Point(95, 10));
        Assert.Equal("elm", page.Between(start, end));

        (start, end) = page.LineAt(new Point(15, 40));
        Assert.Equal("ash", page.Between(start, end));
    }

    [Fact]
    public void A_click_away_from_any_text_takes_nothing()
    {
        var page = Page("oak");

        Assert.False(page.IsOverText(new Point(300, 300)));
        Assert.Equal((0, 0), page.WordAt(new Point(300, 300)));
        Assert.Equal((0, 0), page.LineAt(new Point(300, 300)));
    }

    [Fact]
    public void Each_line_of_a_selection_is_shaded_once()
    {
        var page = Page("oak and", "elm");

        Assert.Equal([new Rect(0, 0, 70, 20), new Rect(0, 30, 30, 20)], page.Highlights(0, page.Length));
    }

    [Fact]
    public void A_wide_gap_between_columns_is_not_shaded()
    {
        var page = Page("ab        cd");

        Assert.Equal(2, page.Highlights(0, page.Length).Count);
    }

    [Fact]
    public void A_word_hyphenated_over_two_lines_copies_with_its_hyphen()
    {
        var page = new PageText([new PageChar('a', new Rect(0, 0, 10, 20)), new PageChar('\u0002', new Rect(10, 0, 10, 20))]);

        Assert.Equal("a-", page.Between(0, 2));
    }
}
