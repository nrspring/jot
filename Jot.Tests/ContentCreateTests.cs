using System.Text.Json;

namespace Jot.Tests;

public class ContentCreateTests
{
    readonly ProjectContentService _content = new(useRecycleBin: false);

    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];

    static string Unix(string text) => text.Replace("\r\n", "\n");

    // ----- Folders -----

    [Fact]
    public void A_folder_is_made_with_a_settings_file_holding_the_name_as_typed()
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFolder(project.Path, "", "  Kitchen Ideas ");

        Assert.True(result.Succeeded);
        Assert.True(Directory.Exists(project.Full("kitchen-ideas")));
        var name = JsonDocument.Parse(project.Get("kitchen-ideas/folder.json")).RootElement.GetProperty("Name").GetString();
        Assert.Equal("Kitchen Ideas", name);
    }

    [Fact]
    public void A_folder_can_be_made_inside_another()
    {
        using var project = new Check.TempFolder();
        project.Put("house/folder.json", "{}");

        Assert.True(_content.CreateFolder(project.Path, "house", "Upstairs").Succeeded);
        Assert.True(Directory.Exists(project.Full("house/upstairs")));
    }

    [Fact]
    public void A_new_folder_is_listed_by_its_title()
    {
        using var project = new Check.TempFolder();
        _content.CreateFolder(project.Path, "", "Kitchen Ideas");

        var entry = Assert.Single(_content.List(project.Path, "").Entries);
        Assert.Equal(("kitchen-ideas", "Kitchen Ideas", true), (entry.Name, entry.DisplayName, entry.IsFolder));
    }

    [Theory]
    [InlineData("", "Use at least one letter or number.")]
    [InlineData("???", "Use at least one letter or number.")]
    [InlineData("nul", "reserved by Windows")]
    [InlineData("Plugins", "kept for Jot's plugins")]
    public void A_folder_name_that_is_not_allowed_is_refused_with_a_reason(string name, string reason)
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFolder(project.Path, "", name);

        Assert.False(result.Succeeded);
        Assert.Contains(reason, result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(project.Path));
    }

    [Fact]
    public void A_folder_called_logs_is_allowed_inside_a_project()
    {
        using var project = new Check.TempFolder();
        Assert.True(_content.CreateFolder(project.Path, "", "Logs").Succeeded);
    }

    [Fact]
    public void A_folder_name_over_the_longest_is_refused()
    {
        using var project = new Check.TempFolder();
        Assert.Equal("Keep the name to 100 characters or fewer.", _content.CreateFolder(project.Path, "", new string('x', 101)).Reason);
    }

    [Fact]
    public void A_folder_is_not_made_where_something_has_the_name()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/keep.md");
        project.Put("shed", "a file");

        var folder = _content.CreateFolder(project.Path, "", "Kitchen");
        var file = _content.CreateFolder(project.Path, "", "Shed");

        Assert.Equal("There is already something named \"kitchen\" here.", folder.Reason);
        Assert.False(file.Succeeded);
        Assert.True(project.Has("kitchen/keep.md"));
        Assert.False(project.Has("kitchen/folder.json"));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../elsewhere")]
    [InlineData("a/../../b")]
    public void A_folder_is_not_made_outside_the_project(string parent)
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFolder(project.Path, parent, "Sneaky");

        Assert.False(result.Succeeded);
        Assert.Equal("That folder is not part of this project.", result.Reason);
    }

    [Fact]
    public void A_folder_is_not_made_in_one_that_has_gone()
    {
        using var project = new Check.TempFolder();
        Assert.Contains("no longer exists", _content.CreateFolder(project.Path, "gone", "New").Reason);
    }

    // ----- Notes -----

    [Fact]
    public void A_note_is_made_with_its_title_as_the_heading()
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateNote(project.Path, "", "Kitchen Plan");

        Assert.True(result.Succeeded);
        Assert.Equal("# Kitchen Plan\n\n", Unix(project.Get("kitchen-plan.md")));
    }

    [Fact]
    public void A_new_note_is_listed_by_its_title()
    {
        using var project = new Check.TempFolder();
        _content.CreateNote(project.Path, "", "Kitchen Plan");

        var entry = Assert.Single(_content.List(project.Path, "").Entries);
        Assert.Equal(("kitchen-plan.md", "Kitchen Plan"), (entry.Name, entry.DisplayName));
    }

    [Theory]
    [InlineData("Plan.md")]
    [InlineData("plan.MD")]
    [InlineData("  Plan .md ")]
    public void An_ending_typed_on_a_note_is_not_counted_twice(string typed)
    {
        using var project = new Check.TempFolder();

        Assert.True(_content.CreateNote(project.Path, "", typed).Succeeded);
        Assert.Equal(["plan.md"], Directory.GetFiles(project.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void A_note_goes_in_the_folder_asked_for()
    {
        using var project = new Check.TempFolder();
        project.Put("house/folder.json", "{}");

        Assert.True(_content.CreateNote(project.Path, "house", "Roof").Succeeded);
        Assert.True(project.Has("house/roof.md"));
    }

    [Fact]
    public void A_note_can_be_called_plugins_because_it_is_only_a_file()
    {
        using var project = new Check.TempFolder();
        Assert.True(_content.CreateNote(project.Path, "", "Plugins").Succeeded);
    }

    [Theory]
    [InlineData("", "Use at least one letter or number.")]
    [InlineData("!!", "Use at least one letter or number.")]
    [InlineData(".md", "Use at least one letter or number.")]
    [InlineData("com1", "reserved by Windows")]
    public void A_note_title_that_is_not_allowed_is_refused_with_a_reason(string title, string reason)
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateNote(project.Path, "", title);

        Assert.False(result.Succeeded);
        Assert.Contains(reason, result.Reason);
        Assert.Empty(Directory.GetFiles(project.Path));
    }

    [Fact]
    public void A_note_title_over_the_longest_is_refused()
    {
        using var project = new Check.TempFolder();

        Assert.Equal("Keep the title to 100 characters or fewer.", _content.CreateNote(project.Path, "", new string('t', 101)).Reason);
        Assert.True(_content.CreateNote(project.Path, "", new string('t', 100)).Succeeded);
    }

    [Fact]
    public void A_note_does_not_replace_one_with_the_same_name()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "# Mine\n\nprecious");

        var result = _content.CreateNote(project.Path, "", "Plan");

        Assert.Equal("There is already something named \"plan.md\" here.", result.Reason);
        Assert.Equal("# Mine\n\nprecious", project.Get("plan.md"));
    }

    [Fact]
    public void A_note_does_not_take_the_name_of_a_folder()
    {
        using var project = new Check.TempFolder();
        Directory.CreateDirectory(project.Full("plan.md"));

        Assert.False(_content.CreateNote(project.Path, "", "Plan").Succeeded);
    }

    [Fact]
    public void A_note_is_not_made_outside_the_project_or_in_a_folder_that_has_gone()
    {
        using var project = new Check.TempFolder();

        Assert.Equal("That folder is not part of this project.", _content.CreateNote(project.Path, "..", "Escape").Reason);
        Assert.Contains("no longer exists", _content.CreateNote(project.Path, "gone", "Lost").Reason);
    }

    // ----- Other files -----

    [Fact]
    public void A_file_is_made_with_the_bytes_given()
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFile(project.Path, "", "Budget 2026", ".xlsx", [1, 2, 3, 4]);

        Assert.True(result.Succeeded);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(project.Full("budget-2026.xlsx")));
    }

    [Theory]
    [InlineData("Budget.xlsx", ".xlsx")]
    [InlineData("Budget.XLSX", ".xlsx")]
    [InlineData("Budget", ".XLSX")]
    [InlineData("Budget.xlsx ", ".xlsx")]
    public void An_ending_typed_on_a_file_is_not_counted_twice(string typed, string extension)
    {
        using var project = new Check.TempFolder();

        Assert.True(_content.CreateFile(project.Path, "", typed, extension, [0]).Succeeded);
        Assert.Equal(["budget.xlsx"], Directory.GetFiles(project.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("xlsx")]
    [InlineData(".")]
    [InlineData("")]
    [InlineData(".md")]
    [InlineData(".MD")]
    [InlineData(".tar.gz")]
    [InlineData(".abcdefghijk")]
    [InlineData(".a b")]
    [InlineData("./x")]
    public void A_file_ending_that_is_not_usable_is_refused(string extension)
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFile(project.Path, "", "Thing", extension, [0]);

        Assert.False(result.Succeeded);
        Assert.Contains("can't be used as a file's ending", result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(project.Path));
    }

    [Fact]
    public void A_file_ending_of_ten_characters_is_usable()
    {
        using var project = new Check.TempFolder();
        Assert.True(_content.CreateFile(project.Path, "", "Thing", ".abcdefghij", [0]).Succeeded);
    }

    [Fact]
    public void A_file_does_not_replace_another_and_leaves_nothing_behind()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("budget.xlsx", [9, 9]);

        var result = _content.CreateFile(project.Path, "", "Budget", ".xlsx", [1]);

        Assert.Equal("There is already something named \"budget.xlsx\" here.", result.Reason);
        Assert.Equal([9, 9], File.ReadAllBytes(project.Full("budget.xlsx")));
        Assert.Equal(["budget.xlsx"], Directory.GetFileSystemEntries(project.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void A_file_gets_no_temporary_name_left_beside_it()
    {
        using var project = new Check.TempFolder();
        _content.CreateFile(project.Path, "", "Budget", ".xlsx", [1]);

        Assert.DoesNotContain(Directory.GetFileSystemEntries(project.Path), x => x.EndsWith(".jot-tmp"));
    }

    [Theory]
    [InlineData("", "Use at least one letter or number.")]
    [InlineData("aux", "reserved by Windows")]
    public void A_file_name_that_is_not_allowed_is_refused_with_a_reason(string title, string reason)
    {
        using var project = new Check.TempFolder();

        var result = _content.CreateFile(project.Path, "", title, ".xlsx", [1]);

        Assert.False(result.Succeeded);
        Assert.Contains(reason, result.Reason);
    }

    [Fact]
    public void A_file_is_not_made_outside_the_project_or_in_a_folder_that_has_gone()
    {
        using var project = new Check.TempFolder();

        Assert.Equal("That folder is not part of this project.", _content.CreateFile(project.Path, "..", "X", ".xlsx", [1]).Reason);
        Assert.Contains("no longer exists", _content.CreateFile(project.Path, "gone", "X", ".xlsx", [1]).Reason);
    }

    // ----- Pictures -----

    [Fact]
    public void A_picture_is_kept_in_a_folder_named_for_its_note()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var result = _content.SaveImage(project.Path, "plan.md", Png, "sketch.png");

        Assert.True(result.Succeeded);
        Assert.Equal("plan.assets/sketch.png", result.RelativeLink);
        Assert.Equal(Png, File.ReadAllBytes(project.Full("plan.assets/sketch.png")));
    }

    [Fact]
    public void A_picture_of_a_note_in_a_folder_is_kept_beside_it()
    {
        using var project = new Check.TempFolder();
        project.Put("house/plan.md");

        var result = _content.SaveImage(project.Path, "house/plan.md", Jpg, "front.jpg");

        Assert.Equal("plan.assets/front.jpg", result.RelativeLink);
        Assert.True(project.Has("house/plan.assets/front.jpg"));
    }

    [Theory]
    [InlineData("GIF89a", ".gif")]
    [InlineData("GIF87a", ".gif")]
    public void Pictures_of_other_kinds_are_kept_with_their_own_ending(string head, string extension)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var result = _content.SaveImage(project.Path, "plan.md", [.. Encoding.ASCII.GetBytes(head), 0, 0], "anim");

        Assert.True(result.Succeeded);
        Assert.EndsWith(extension, result.RelativeLink);
    }

    [Fact]
    public void A_web_picture_and_a_bitmap_are_kept()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        byte[] webp = [.. "RIFF"u8, 1, 0, 0, 0, .. "WEBPVP8 "u8];
        var bmp = new byte[30];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';

        Assert.EndsWith(".webp", _content.SaveImage(project.Path, "plan.md", webp, "a").RelativeLink);
        Assert.EndsWith(".bmp", _content.SaveImage(project.Path, "plan.md", bmp, "b").RelativeLink);
    }

    [Theory]
    [InlineData("a b c.png", "a-b-c.png")]
    [InlineData("What's up? (v2).png", "What-s-up-v2.png")]
    [InlineData("under_score.png", "under_score.png")]
    [InlineData("--dashes--.png", "dashes.png")]
    [InlineData("ab.png", "image-ab.png")]
    [InlineData("abcd.png", "image-abcd.png")]
    [InlineData("abcde.png", "abcde.png")]
    [InlineData("com.png", "image-com.png")]
    public void A_picture_is_named_from_the_file_it_came_from(string name, string expected)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        Assert.Equal("plan.assets/" + expected, _content.SaveImage(project.Path, "plan.md", Png, name).RelativeLink);
    }

    [Fact]
    public void A_long_picture_name_is_cut()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var link = _content.SaveImage(project.Path, "plan.md", Png, new string('x', 100) + ".png").RelativeLink!;

        Assert.Equal("plan.assets/" + new string('x', 60) + ".png", link);
    }

    [Fact]
    public void A_picture_with_no_usable_name_is_named_for_the_time()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var first = _content.SaveImage(project.Path, "plan.md", Png, "***.png").RelativeLink!;
        var second = _content.SaveImage(project.Path, "plan.md", Png, null).RelativeLink!;

        // Pasted in the same second, the second gets a number; in the next second it has a time of its own.
        Assert.Matches(@"^plan\.assets/image-\d{8}-\d{6}\.png$", first);
        Assert.Matches(@"^plan\.assets/image-\d{8}-\d{6}(-2)?\.png$", second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Two_pictures_with_one_name_are_both_kept()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var first = _content.SaveImage(project.Path, "plan.md", Png, "screenshot.png").RelativeLink;
        var second = _content.SaveImage(project.Path, "plan.md", Jpg, "screenshot.jpg").RelativeLink;
        var third = _content.SaveImage(project.Path, "plan.md", Png, "screenshot.png").RelativeLink;

        // The picture's kind decides its ending, so only the second PNG has a name that is taken.
        Assert.Equal(["plan.assets/screenshot.png", "plan.assets/screenshot.jpg", "plan.assets/screenshot-2.png"], [first, second, third]);
    }

    [Fact]
    public void A_picture_link_is_ready_for_markdown_when_the_note_has_spaces()
    {
        using var project = new Check.TempFolder();
        project.Put("My Note.md");

        Assert.Equal("My%20Note.assets/picture.png", _content.SaveImage(project.Path, "My Note.md", Png, "picture.png").RelativeLink);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 1, 2, 3 })]
    [InlineData(new byte[] { 0x89, 0x50 })]
    public void Something_that_is_not_a_picture_is_refused(byte[] bytes)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        var result = _content.SaveImage(project.Path, "plan.md", bytes, "x.png");

        Assert.False(result.Succeeded);
        Assert.Contains("isn't a picture Jot can save", result.Reason);
        Assert.False(project.Has("plan.assets"));
    }

    [Fact]
    public void A_picture_over_the_largest_is_refused()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        var big = new byte[20 * 1024 * 1024 + 1];
        Png.CopyTo(big, 0);

        var result = _content.SaveImage(project.Path, "plan.md", big, "big.png");

        Assert.False(result.Succeeded);
        Assert.Contains("too large", result.Reason);
    }

    [Fact]
    public void A_picture_is_not_kept_where_a_file_has_the_pictures_folders_name()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("plan.assets", "a file");

        var result = _content.SaveImage(project.Path, "plan.md", Png, "x.png");

        Assert.False(result.Succeeded);
        Assert.Contains("named \"plan.assets\"", result.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../other.md")]
    public void A_picture_is_not_kept_for_something_outside_the_project(string note)
    {
        using var project = new Check.TempFolder();

        var result = _content.SaveImage(project.Path, note, Png, "x.png");

        Assert.False(result.Succeeded);
        Assert.Equal("That note is not part of this project.", result.Reason);
    }

    [Fact]
    public void A_picture_is_not_kept_for_a_note_in_a_folder_that_has_gone()
    {
        using var project = new Check.TempFolder();

        Assert.Contains("no longer exists", _content.SaveImage(project.Path, "gone/plan.md", Png, "x.png").Reason);
    }

    [Fact]
    public void A_picture_name_a_picture_in_the_trash_had_is_not_used_again()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put(".trash/plan.assets/screenshot.png");

        Assert.Equal("plan.assets/screenshot-2.png", _content.SaveImage(project.Path, "plan.md", Png, "screenshot.png").RelativeLink);
    }
}
