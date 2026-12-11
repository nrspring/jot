namespace Jot.Tests;

public class ContentListTests
{
    readonly ProjectContentService _content = new(useRecycleBin: false);

    string[] Names(string project, string folder = "") => _content.List(project, folder).Entries.Select(x => x.Name).ToArray();

    [Fact]
    public void An_empty_project_lists_nothing()
    {
        using var project = new Check.TempFolder();

        var listing = _content.List(project.Path, "");

        Assert.Empty(listing.Entries);
        Assert.Null(listing.Error);
    }

    [Fact]
    public void Folders_come_first_then_files_each_by_name_in_any_case()
    {
        using var project = new Check.TempFolder();
        project.Put("banana.txt");
        project.Put("Apple.txt");
        project.Put("cherry.txt");
        project.Put("zeta/x.md");
        project.Put("Alpha/x.md");

        Assert.Equal(["Alpha", "zeta", "Apple.txt", "banana.txt", "cherry.txt"], Names(project.Path));
    }

    [Fact]
    public void A_note_is_listed_and_sorted_by_its_heading_not_its_file_name()
    {
        using var project = new Check.TempFolder();
        project.Put("a-file.md", "# Zebra");
        project.Put("z-file.md", "# Aardvark");

        var entries = _content.List(project.Path, "").Entries;

        Assert.Equal(["Aardvark", "Zebra"], entries.Select(x => x.DisplayName));
        Assert.Equal(["z-file.md", "a-file.md"], entries.Select(x => x.Name));
    }

    [Fact]
    public void A_starred_item_comes_before_the_rest_even_before_folders()
    {
        using var project = new Check.TempFolder();
        project.Put("folder/x.md");
        project.Put("a.txt");
        project.Put("b.txt");
        _content.SetStarred(project.Path, "b.txt", true);

        Assert.Equal(["b.txt", "folder", "a.txt"], Names(project.Path));
        Assert.True(_content.List(project.Path, "").Entries[0].IsStarred);
    }

    [Theory]
    [InlineData("# Title\n\ntext", "Title")]
    [InlineData("\n\n# Title", "Title")]
    [InlineData("   # Title   \nx", "Title")]
    [InlineData("#   Spaced   ", "Spaced")]
    [InlineData("# Title\n# Second", "Title")]
    public void A_note_is_listed_by_its_first_heading(string text, string title)
    {
        using var project = new Check.TempFolder();
        project.Put("note.md", text);

        Assert.Equal(title, _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no heading here")]
    [InlineData("text first\n# Heading later")]
    [InlineData("## Second level")]
    [InlineData("#NoSpace")]
    [InlineData("# ")]
    [InlineData("\n\n\n\n\n\n# Too far down")]
    public void A_note_without_a_usable_heading_is_listed_by_its_file_name(string text)
    {
        using var project = new Check.TempFolder();
        project.Put("my-note.md", text);

        Assert.Equal("my-note", _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Fact]
    public void A_file_that_is_not_a_note_is_listed_by_its_name_and_not_by_what_is_in_it()
    {
        using var project = new Check.TempFolder();
        project.Put("list.txt", "# Not a title");

        Assert.Equal("list.txt", _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Fact]
    public void A_note_ending_in_capitals_is_a_note()
    {
        using var project = new Check.TempFolder();
        project.Put("SHOUT.MD", "# Loud");

        Assert.Equal("Loud", _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Fact]
    public void A_folder_is_listed_by_the_name_in_its_settings()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen-ideas/folder.json", "{ \"Name\": \"Kitchen Ideas\" }");

        var entry = _content.List(project.Path, "").Entries.Single();

        Assert.Equal(("kitchen-ideas", "Kitchen Ideas", true), (entry.Name, entry.DisplayName, entry.IsFolder));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("{ \"Name\": \"\" }")]
    [InlineData("{ \"Name\": \"  \" }")]
    [InlineData("{ \"Other\": 1 }")]
    public void A_folder_whose_settings_give_no_name_is_listed_by_its_own(string settings)
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/folder.json", settings);

        Assert.Equal("kitchen", _content.List(project.Path, "").Entries.Single().DisplayName);
    }

    [Fact]
    public void A_file_says_how_big_it_is_and_a_folder_says_nothing()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("data.bin", new byte[1234]);
        project.Put("folder/x.md");

        var entries = _content.List(project.Path, "").Entries;

        Assert.Equal(0, entries.Single(x => x.IsFolder).Size);
        Assert.Equal(1234, entries.Single(x => !x.IsFolder).Size);
    }

    [Fact]
    public void An_entry_says_where_it_is_relative_to_the_project()
    {
        using var project = new Check.TempFolder();
        project.Put("house/roof/plan.md", "# Roof plan");

        var entry = _content.List(project.Path, Path.Combine("house", "roof")).Entries.Single();

        Assert.Equal(Path.Combine("house", "roof", "plan.md"), entry.RelativePath);
        Assert.Equal(new FileInfo(project.Full("house/roof/plan.md")).LastWriteTime, entry.LastModified);
    }

    [Fact]
    public void A_folder_says_whether_there_is_anything_in_it_to_show()
    {
        using var project = new Check.TempFolder();
        Directory.CreateDirectory(project.Full("empty"));
        project.Put("only-settings/folder.json", "{}");
        project.Put("only-hidden/.secret");
        project.Put("only-pictures/plan.assets/a.png");
        project.Put("with-note/a.md");
        project.Put("with-folder/inner/x.md");

        var has = _content.List(project.Path, "").Entries.ToDictionary(x => x.Name, x => x.HasChildren);

        Assert.False(has["empty"]);
        Assert.False(has["only-settings"]);
        Assert.False(has["only-hidden"]);
        Assert.False(has["only-pictures"]);
        Assert.True(has["with-note"]);
        Assert.True(has["with-folder"]);
    }

    [Fact]
    public void Jots_own_files_and_hidden_things_are_left_out()
    {
        using var project = new Check.TempFolder();
        project.Put("project.json", "{}");
        project.Put("folder.json", "{}");
        project.Put(".hidden.md");
        project.Put(".trash/old.md");
        project.Put("plan.md.jot-tmp");
        project.Put("plan.assets/a.png");
        project.Put("PLAN2.ASSETS/a.png");
        project.Put("plugins/thing/x.dll");
        project.Put("Plugins/y.dll");
        project.Put("shown.md", "# Shown");

        Assert.Equal(["shown.md"], Names(project.Path));
    }

    [Fact]
    public void A_project_settings_file_is_only_hidden_at_the_top_of_the_project()
    {
        using var project = new Check.TempFolder();
        project.Put("project.json", "{}");
        project.Put("inner/project.json", "{}");
        project.Put("inner/folder.json", "{}");

        Assert.DoesNotContain("project.json", Names(project.Path));
        Assert.Equal(["project.json"], Names(project.Path, "inner"));
    }

    [Fact]
    public void A_hidden_attribute_hides_a_file()
    {
        using var project = new Check.TempFolder();
        var hidden = project.Put("secret.txt");
        project.Put("open.txt");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        Assert.Equal(["open.txt"], Names(project.Path));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../elsewhere")]
    [InlineData("a/../..")]
    public void A_folder_outside_the_project_is_not_listed(string folder)
    {
        using var project = new Check.TempFolder();

        var listing = _content.List(project.Path, folder);

        Assert.Empty(listing.Entries);
        Assert.Equal("That folder is not part of this project.", listing.Error);
    }

    [Fact]
    public void A_folder_that_has_gone_says_so()
    {
        using var project = new Check.TempFolder();

        var listing = _content.List(project.Path, "gone");

        Assert.Empty(listing.Entries);
        Assert.Contains("no longer exists", listing.Error);
    }

    [Fact]
    public void A_file_is_not_a_folder_to_list()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        Assert.NotNull(_content.List(project.Path, "plan.md").Error);
    }

    [Fact]
    public void A_folder_can_be_asked_for_with_either_slash_and_a_trailing_one()
    {
        using var project = new Check.TempFolder();
        project.Put("house/roof/plan.md");

        Assert.Equal(["plan.md"], Names(project.Path, "house/roof"));
        Assert.Equal(["plan.md"], Names(project.Path, "house\\roof"));
        Assert.Equal(["plan.md"], Names(project.Path, "house/roof/"));
    }

    [Fact]
    public void Listing_does_not_change_what_is_on_disk()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/a.md", "# A");

        _content.List(project.Path, "");
        _content.List(project.Path, "kitchen");

        Assert.False(project.Has("kitchen/folder.json"));
        Assert.False(project.Has("project.json"));
    }

    // ----- Stamp -----

    [Fact]
    public void The_stamp_of_a_folder_that_is_not_there_or_not_in_the_project_is_nothing()
    {
        using var project = new Check.TempFolder();

        Assert.Null(_content.Stamp(project.Path, "gone"));
        Assert.Null(_content.Stamp(project.Path, ".."));
    }

    [Fact]
    public void The_stamp_is_the_same_until_something_changes()
    {
        using var project = new Check.TempFolder();
        project.Put("a.md", "# A");

        Assert.Equal(_content.Stamp(project.Path, ""), _content.Stamp(project.Path, ""));
    }

    [Fact]
    public void The_stamp_ignores_the_order_files_were_made_in()
    {
        using var first = new Check.TempFolder();
        using var second = new Check.TempFolder();
        foreach (var name in new[] { "b.txt", "a.txt", "c.txt" })
            first.Put(name);
        foreach (var name in new[] { "c.txt", "b.txt", "a.txt" })
            second.Put(name);

        Assert.Equal(_content.Stamp(first.Path, ""), _content.Stamp(second.Path, ""));
    }

    // ----- Describe -----

    [Fact]
    public void A_missing_hidden_or_settings_file_is_not_described()
    {
        using var project = new Check.TempFolder();
        project.Put(".hidden.md");
        project.Put("folder.json");
        project.Put("plan.assets/a.png");

        Assert.Null(_content.Describe(project.Path, ".hidden.md"));
        Assert.Null(_content.Describe(project.Path, "folder.json"));
        Assert.Null(_content.Describe(project.Path, "plan.assets"));
        Assert.Null(_content.Describe(project.Path, "gone.md"));
    }

    [Fact]
    public void A_file_in_a_deep_folder_is_described_with_its_path()
    {
        using var project = new Check.TempFolder();
        project.Put("a/b/c.md", "# Deep");

        var entry = _content.Describe(project.Path, Path.Combine("a", "b", "c.md"));

        Assert.Equal(("c.md", "Deep", Path.Combine("a", "b", "c.md")), (entry!.Name, entry.DisplayName, entry.RelativePath));
    }
}
