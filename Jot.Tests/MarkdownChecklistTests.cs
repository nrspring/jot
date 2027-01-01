using Jot.Services.Notes;

namespace Jot.Tests;

public class MarkdownChecklistTests
{
    static MarkdownChecklist List(string text) => MarkdownChecklist.Find(text.Split('\n'), 0)!.List;

    static string Text(MarkdownChecklist list) => string.Join('\n', list.Write());

    [Theory]
    [InlineData("- [ ] a\n- [x] b")]
    [InlineData("* [ ] a\n\n* [ ] b")]
    [InlineData("- [ ] a\n  more about a\n\n  - plain bullet\n- [ ] b")]
    [InlineData("> - [ ] a\n>\n> - [ ] b")]
    [InlineData("1. [ ] a\n1. [ ] b")]
    [InlineData("- [ ] a\n  ```\n  - [ ] code\n  ```\n- [ ] b")]
    public void A_list_is_written_as_it_was_read(string text) => Assert.Equal(text, Text(List(text)));

    [Fact]
    public void A_list_ends_where_its_items_do()
    {
        var found = MarkdownChecklist.FindAll(["words", "- [ ] a", "", "words", "- [ ] b", "- plain"]).ToList();

        Assert.Equal([(1, 1), (4, 1)], found.Select(x => (x.FirstLine, x.LineCount)));
    }

    [Fact]
    public void Boxes_in_code_are_not_a_list() => Assert.Empty(MarkdownChecklist.FindAll(["```", "- [ ] a", "```"]));

    [Fact]
    public void Lines_are_matched_to_items()
    {
        var list = List("- [ ] a\n  note\n\n- [ ] b");

        Assert.Equal([0, 0, 0, 1], Enumerable.Range(0, 4).Select(list.ItemAtLine));
        Assert.Equal(3, list.LineOf(1));
    }

    [Fact]
    public void Moving_an_item_takes_what_is_under_it()
    {
        var list = List("- [ ] a\n- [ ] b\n  - [x] c\n- [ ] d");

        Assert.Equal(0, list.MoveUp(1));
        Assert.Equal("- [ ] b\n  - [x] c\n- [ ] a\n- [ ] d", Text(list));
        Assert.Equal(1, list.MoveDown(0));
        Assert.Equal("- [ ] a\n- [ ] b\n  - [x] c\n- [ ] d", Text(list));
    }

    [Fact]
    public void Indenting_and_outdenting_shift_everything_under_the_item()
    {
        var list = List("- [ ] a\n- [ ] b\n  note\n  - [ ] c");

        list.Indent(1);
        Assert.Equal("- [ ] a\n  - [ ] b\n    note\n    - [ ] c", Text(list));
        Assert.Equal([0, 1, 2], Enumerable.Range(0, 3).Select(list.Level));

        list.Outdent(1);
        Assert.Equal("- [ ] a\n- [ ] b\n  note\n  - [ ] c", Text(list));
    }

    [Fact]
    public void The_first_item_cannot_be_indented()
    {
        var list = List("- [ ] a\n- [ ] b");

        list.Indent(0);
        Assert.False(list.CanIndent(0));
        Assert.Equal("- [ ] a\n- [ ] b", Text(list));
    }

    [Fact]
    public void Deleting_an_item_moves_what_was_under_it_out()
    {
        var list = List("- [ ] a\n  - [ ] b\n    - [ ] c");

        list.Delete(0);
        Assert.Equal("- [ ] b\n  - [ ] c", Text(list));
    }

    [Fact]
    public void An_item_added_after_a_parent_is_its_first_child()
    {
        var list = List("- [ ] a\n  - [x] b");

        Assert.Equal(1, list.AddAfter(0, "new"));
        Assert.Equal("- [ ] a\n  - [ ] new\n  - [x] b", Text(list));
    }

    [Fact]
    public void Numbered_items_are_numbered_again()
    {
        var list = List("3. [ ] a\n4. [ ] b\n5. [ ] c");

        list.MoveUp(2);
        Assert.Equal("3. [ ] a\n4. [ ] c\n5. [ ] b", Text(list));
    }
}
