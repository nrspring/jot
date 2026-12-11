namespace Jot.Tests;

public class NoteTitlesTests
{
    [Theory]
    [InlineData("# Old\n\nbody", "New", "# New\n\nbody")]
    [InlineData("# Old", "New", "# New")]
    [InlineData("\n\n# Old\ntext", "New", "\n\n# New\ntext")]
    [InlineData("body only", "New", "# New\n\nbody only")]
    [InlineData("## Sub heading\ntext", "New", "# New\n\n## Sub heading\ntext")]
    [InlineData("#NoSpace\ntext", "New", "# New\n\n#NoSpace\ntext")]
    [InlineData("", "New", "# New\n\n")]
    [InlineData("\n\n\nbody", "New", "# New\n\nbody")]
    [InlineData("# Old\r\nline\r\n", "New", "# New\nline\n")]
    [InlineData("# Old\rline", "New", "# New\nline")]
    public void WithTitle_puts_the_title_in_the_first_heading(string text, string title, string expected) =>
        Assert.Equal(expected, NoteTitles.WithTitle(text, title));

    [Fact]
    public void WithTitle_only_replaces_the_first_heading()
    {
        Assert.Equal("# New\n\ntext\n# Another", NoteTitles.WithTitle("# Old\n\ntext\n# Another", "New"));
    }

    [Theory]
    [InlineData("[[Old]]", "[[New]]", 1)]
    [InlineData("[[Old#Heading]]", "[[New#Heading]]", 1)]
    [InlineData("[[Old|shown words]]", "[[New|shown words]]", 1)]
    [InlineData("[[Folder/Old]]", "[[Folder/New]]", 1)]
    [InlineData("[[A/B/Old|text]]", "[[A/B/New|text]]", 1)]
    [InlineData("![[Old]]", "![[New]]", 1)]
    [InlineData("[[old]]", "[[New]]", 1)]
    [InlineData("[[OLD#h]]", "[[New#h]]", 1)]
    [InlineData("[[Old\\|text]]", "[[New\\|text]]", 1)]
    [InlineData("[[Old]] and [[Old]]", "[[New]] and [[New]]", 2)]
    [InlineData("[[Other]]", "[[Other]]", 0)]
    [InlineData("[[Older]]", "[[Older]]", 0)]
    [InlineData("[[Prefix Old]]", "[[Prefix Old]]", 0)]
    [InlineData("Old without brackets", "Old without brackets", 0)]
    [InlineData("[Old](Old.md)", "[Old](Old.md)", 0)]
    public void RenameLinks_follows_links_to_the_old_title(string text, string expected, int count)
    {
        Assert.Equal(expected, NoteTitles.RenameLinks(text, "Old", "New", out var changed));
        Assert.Equal(count, changed);
    }

    [Fact]
    public void RenameLinks_leaves_code_alone()
    {
        Assert.Equal("`[[Old]]` and [[New]]", NoteTitles.RenameLinks("`[[Old]]` and [[Old]]", "Old", "New", out var inline));
        Assert.Equal(1, inline);

        Assert.Equal("```\n[[Old]]\n```\n[[New]]", NoteTitles.RenameLinks("```\n[[Old]]\n```\n[[Old]]", "Old", "New", out var fenced));
        Assert.Equal(1, fenced);

        Assert.Equal("~~~\n[[Old]]\n~~~", NoteTitles.RenameLinks("~~~\n[[Old]]\n~~~", "Old", "New", out var tilde));
        Assert.Equal(0, tilde);
    }

    [Fact]
    public void RenameLinks_treats_the_titles_as_text_not_patterns()
    {
        Assert.Equal("[[Plan B]]", NoteTitles.RenameLinks("[[C++ (plan)]]", "C++ (plan)", "Plan B", out var count));
        Assert.Equal(1, count);

        Assert.Equal("[[Cost $1 \\1]]", NoteTitles.RenameLinks("[[Old]]", "Old", "Cost $1 \\1", out _));
        Assert.Equal("[[x]]", NoteTitles.RenameLinks("[[a.c]]", "a.c", "x", out _));
        Assert.Equal("[[abc]]", NoteTitles.RenameLinks("[[abc]]", "a.c", "x", out _));
    }

    [Fact]
    public void OutsideCode_changes_only_what_is_not_code()
    {
        Assert.Equal("A `b` C", NoteTitles.OutsideCode("a `b` c", text => text.ToUpperInvariant()));
        Assert.Equal("A `b` C `d` E", NoteTitles.OutsideCode("a `b` c `d` e", text => text.ToUpperInvariant()));
        Assert.Equal("X\n```\nkeep\n```\nY", NoteTitles.OutsideCode("x\n```\nkeep\n```\ny", text => text.ToUpperInvariant()));
    }

    [Fact]
    public void OutsideCode_treats_an_unfinished_fence_as_code_to_the_end()
    {
        Assert.Equal("A\n```\nb\nc", NoteTitles.OutsideCode("a\n```\nb\nc", text => text.ToUpperInvariant()));
    }

    [Fact]
    public void OutsideCode_keeps_the_line_breaks_and_blank_lines()
    {
        Assert.Equal("A\n\nB\n", NoteTitles.OutsideCode("a\n\nb\n", text => text.ToUpperInvariant()));
    }
}
