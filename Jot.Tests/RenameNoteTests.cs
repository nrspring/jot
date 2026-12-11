namespace Jot.Tests;

public class RenameNoteTests
{
    readonly ProjectContentService _content = new(useRecycleBin: false);

    static string Unix(string text) => text.Replace("\r\n", "\n");

    [Fact]
    public void A_note_takes_the_new_title_as_its_heading_and_keeps_its_file_name()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n\nbody\n");

        var result = _content.RenameNote(project.Path, "plan.md", "  New plan  ");

        Assert.True(result.Succeeded);
        Assert.Equal("# New plan\n\nbody\n", Unix(project.Get("plan.md")));
        Assert.Equal("New plan", _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Fact]
    public void A_note_without_a_heading_gets_one()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "just words\n");

        Assert.True(_content.RenameNote(project.Path, "plan.md", "Titled").Succeeded);
        Assert.Equal("# Titled\n\njust words\n", Unix(project.Get("plan.md")));
    }

    [Fact]
    public void Renaming_keeps_the_notes_line_endings()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("plan.md", "# Old\r\nbody\r\n"u8.ToArray());

        _content.RenameNote(project.Path, "plan.md", "New");

        Assert.Equal("# New\r\nbody\r\n"u8.ToArray(), File.ReadAllBytes(project.Full("plan.md")));
    }

    [Fact]
    public void Links_to_the_old_title_in_other_notes_follow_it()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n");
        project.Put("other.md", "# Other\n\nSee [[Old plan]] and [[old plan#Part|the part]].\n");

        var result = _content.RenameNote(project.Path, "plan.md", "New plan");

        Assert.Equal("Updated the links in 1 other note.", result.Reason);
        Assert.Equal("# Other\n\nSee [[New plan]] and [[New plan#Part|the part]].\n", Unix(project.Get("other.md")));
    }

    [Fact]
    public void The_count_of_notes_whose_links_changed_is_said()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n");
        project.Put("one.md", "[[Old plan]]");
        project.Put("two.md", "[[Old plan]]");
        project.Put("sub/three.md", "![[Old plan]]");
        project.Put("four.md", "no links at all");

        var result = _content.RenameNote(project.Path, "plan.md", "New plan");

        Assert.Equal("Updated the links in 3 notes.", result.Reason);
        Assert.Equal("![[New plan]]", project.Get("sub/three.md"));
        Assert.Equal("no links at all", project.Get("four.md"));
    }

    [Fact]
    public void A_link_inside_code_is_left_as_written()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n");
        project.Put("other.md", "`[[Old plan]]`\n\n```\n[[Old plan]]\n```\n");

        var result = _content.RenameNote(project.Path, "plan.md", "New plan");

        Assert.Null(result.Reason);
        Assert.Equal("`[[Old plan]]`\n\n```\n[[Old plan]]\n```\n", Unix(project.Get("other.md")));
    }

    [Fact]
    public void A_note_linking_to_itself_is_changed_but_not_counted()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n\nSee [[Old plan]] again.\n");

        var result = _content.RenameNote(project.Path, "plan.md", "New plan");

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.Contains("See [[New plan]] again.", project.Get("plan.md"));
    }

    [Fact]
    public void Links_are_left_alone_when_another_note_has_the_old_title_too()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n");
        project.Put("twin.md", "# Old plan\n");
        project.Put("other.md", "[[Old plan]]");

        var result = _content.RenameNote(project.Path, "plan.md", "New plan");

        Assert.True(result.Succeeded);
        Assert.Contains("Another note is also called \"Old plan\"", result.Reason);
        Assert.Equal("[[Old plan]]", project.Get("other.md"));
        Assert.Contains("# New plan", project.Get("plan.md"));
    }

    [Fact]
    public void A_note_that_was_listed_by_its_file_name_has_no_links_to_follow()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "no heading\n");
        project.Put("other.md", "[[plan]]");

        var result = _content.RenameNote(project.Path, "plan.md", "Titled");

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.Equal("[[plan]]", project.Get("other.md"));
    }

    [Fact]
    public void A_title_that_only_changes_case_does_not_touch_links()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old plan\n");
        project.Put("other.md", "[[Old plan]]");

        var result = _content.RenameNote(project.Path, "plan.md", "OLD PLAN");

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.Equal("[[Old plan]]", project.Get("other.md"));
        Assert.Contains("# OLD PLAN", project.Get("plan.md"));
    }

    [Fact]
    public void A_note_in_a_folder_is_renamed_and_links_from_anywhere_follow()
    {
        using var project = new Check.TempFolder();
        project.Put("house/plan.md", "# Old plan\n");
        project.Put("garden/notes.md", "[[house/Old plan]]");

        var result = _content.RenameNote(project.Path, Path.Combine("house", "plan.md"), "Roof plan");

        Assert.Equal("Updated the links in 1 other note.", result.Reason);
        Assert.Equal("[[house/Roof plan]]", project.Get("garden/notes.md"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_note_must_have_a_title(string title)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old\n");

        var result = _content.RenameNote(project.Path, "plan.md", title);

        Assert.Equal((false, "Give the note a title."), (result.Succeeded, result.Reason));
        Assert.Equal("# Old\n", project.Get("plan.md"));
    }

    [Theory]
    [InlineData("two\nlines")]
    [InlineData("two\rlines")]
    public void A_title_is_one_line(string title)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old\n");

        var result = _content.RenameNote(project.Path, "plan.md", title);

        Assert.Equal((false, "A title is one line."), (result.Succeeded, result.Reason));
    }

    [Fact]
    public void A_title_over_the_longest_is_refused()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Old\n");

        var result = _content.RenameNote(project.Path, "plan.md", new string('t', 101));

        Assert.Equal("Keep the title to 100 characters or fewer.", result.Reason);
        Assert.Equal("# Old\n", project.Get("plan.md"));
    }

    [Theory]
    [InlineData("list.txt")]
    [InlineData("data.csv")]
    [InlineData("folder")]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../plan.md")]
    public void Only_a_note_of_the_project_can_be_given_a_title(string path)
    {
        using var project = new Check.TempFolder();
        project.Put("list.txt", "x");
        project.Put("data.csv", "x");
        Directory.CreateDirectory(project.Full("folder"));

        var result = _content.RenameNote(project.Path, path, "Title");

        Assert.False(result.Succeeded);
        Assert.Equal("That is not a note of this project.", result.Reason);
    }

    [Fact]
    public void A_note_that_has_gone_cannot_be_renamed()
    {
        using var project = new Check.TempFolder();

        var result = _content.RenameNote(project.Path, "gone.md", "Title");

        Assert.False(result.Succeeded);
        Assert.Contains("no longer exists", result.Reason);
        Assert.False(project.Has("gone.md"));
    }

    [Fact]
    public void A_note_that_is_not_text_cannot_be_renamed()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("odd.md", [0x23, 0x20, 0, 1, 2]);

        var result = _content.RenameNote(project.Path, "odd.md", "Title");

        Assert.False(result.Succeeded);
        Assert.Equal([0x23, 0x20, 0, 1, 2], File.ReadAllBytes(project.Full("odd.md")));
    }

    // ----- Moving -----

    [Fact]
    public void A_file_is_moved_into_a_folder_keeping_its_name()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "pdf");
        project.Put("house/folder.json", "{}");

        var result = _content.Move(project.Path, "quote.pdf", "house");

        Assert.True(result.Succeeded);
        Assert.False(project.Has("quote.pdf"));
        Assert.Equal("pdf", project.Get("house/quote.pdf"));
    }

    [Fact]
    public void A_note_takes_its_pictures_with_it()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "![a](plan.assets/a.png)");
        project.Put("plan.assets/a.png", "png");
        project.Put("house/folder.json", "{}");

        Assert.True(_content.Move(project.Path, "plan.md", "house").Succeeded);

        Assert.True(project.Has("house/plan.assets/a.png"));
        Assert.False(project.Has("plan.assets"));
        Assert.Equal("![a](plan.assets/a.png)", project.Get("house/plan.md"));
    }

    [Fact]
    public void A_file_can_be_moved_up_to_the_project_folder()
    {
        using var project = new Check.TempFolder();
        project.Put("house/quote.pdf", "pdf");

        Assert.True(_content.Move(project.Path, Path.Combine("house", "quote.pdf"), "").Succeeded);
        Assert.True(project.Has("quote.pdf"));
    }

    [Fact]
    public void A_folder_is_moved_with_what_is_in_it()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/a.md", "# A");
        project.Put("kitchen/deep/b.md", "# B");
        project.Put("house/folder.json", "{}");

        Assert.True(_content.Move(project.Path, "kitchen", "house").Succeeded);

        Assert.True(project.Has("house/kitchen/a.md"));
        Assert.True(project.Has("house/kitchen/deep/b.md"));
        Assert.False(project.Has("kitchen"));
    }

    [Fact]
    public void Moving_to_the_folder_it_is_already_in_does_nothing()
    {
        using var project = new Check.TempFolder();
        project.Put("house/quote.pdf", "pdf");

        var result = _content.Move(project.Path, Path.Combine("house", "quote.pdf"), "house");

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.True(project.Has("house/quote.pdf"));
    }

    [Theory]
    [InlineData("kitchen", "kitchen")]
    [InlineData("kitchen", "kitchen/deep")]
    public void A_folder_is_not_moved_into_itself(string folder, string target)
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/deep/b.md");

        var result = _content.Move(project.Path, folder, target);

        Assert.False(result.Succeeded);
        Assert.Equal("A folder can't be moved into itself.", result.Reason);
        Assert.True(project.Has("kitchen/deep/b.md"));
    }

    [Fact]
    public void A_folder_whose_name_starts_like_the_other_is_not_inside_it()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/a.md");
        project.Put("kitchen-two/folder.json", "{}");

        Assert.True(_content.Move(project.Path, "kitchen", "kitchen-two").Succeeded);
        Assert.True(project.Has("kitchen-two/kitchen/a.md"));
    }

    [Fact]
    public void A_move_never_replaces_something_with_the_same_name()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "mine");
        project.Put("house/quote.pdf", "theirs");

        var result = _content.Move(project.Path, "quote.pdf", "house");

        Assert.False(result.Succeeded);
        Assert.Contains("already something named \"quote.pdf\"", result.Reason);
        Assert.Equal("mine", project.Get("quote.pdf"));
        Assert.Equal("theirs", project.Get("house/quote.pdf"));
    }

    [Fact]
    public void A_note_is_not_moved_where_its_pictures_folder_would_collide()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "x");
        project.Put("plan.assets/a.png", "mine");
        project.Put("house/plan.assets/b.png", "theirs");

        var result = _content.Move(project.Path, "plan.md", "house");

        Assert.False(result.Succeeded);
        Assert.Contains("where this note's pictures would go", result.Reason);
        Assert.True(project.Has("plan.md"));
        Assert.True(project.Has("plan.assets/a.png"));
        Assert.False(project.Has("house/plan.md"));
    }

    [Theory]
    [InlineData("", "house")]
    [InlineData("..", "house")]
    [InlineData("quote.pdf", "..")]
    [InlineData("../outside.pdf", "house")]
    public void Nothing_is_moved_from_or_to_outside_the_project(string source, string target)
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "pdf");
        project.Put("house/folder.json", "{}");

        var result = _content.Move(project.Path, source, target);

        Assert.False(result.Succeeded);
        Assert.Equal("That is not part of this project.", result.Reason);
        Assert.True(project.Has("quote.pdf"));
    }

    [Fact]
    public void Something_that_has_gone_or_a_target_that_has_gone_is_refused()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "pdf");

        Assert.Contains("no longer exists", _content.Move(project.Path, "gone.pdf", "").Reason);
        Assert.Contains("no longer exists", _content.Move(project.Path, "quote.pdf", "gone").Reason);
    }

    [Theory]
    [InlineData("folder.json")]
    [InlineData("project.json")]
    public void Jots_own_settings_files_are_not_moved(string name)
    {
        using var project = new Check.TempFolder();
        project.Put(name, "{}");
        project.Put("house/folder.json", "{}");

        var result = _content.Move(project.Path, name, "house");

        Assert.False(result.Succeeded);
        Assert.Contains("can't be moved", result.Reason);
        Assert.True(project.Has(name));
    }

    [Fact]
    public void Links_to_a_moved_file_are_rewritten_and_the_count_is_said()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "pdf");
        project.Put("house/folder.json", "{}");
        project.Put("index.md", "# Index\n\n[the quote](quote.pdf)\n");

        var result = _content.Move(project.Path, "quote.pdf", "house");

        Assert.Equal("Updated the links in 1 note.", result.Reason);
        Assert.Equal("# Index\n\n[the quote](house/quote.pdf)\n", Unix(project.Get("index.md")));
    }

    [Fact]
    public void A_move_that_breaks_no_links_says_nothing()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf", "pdf");
        project.Put("house/folder.json", "{}");
        project.Put("index.md", "# Index\n\nnothing links to it\n");

        Assert.Null(_content.Move(project.Path, "quote.pdf", "house").Reason);
    }
}
