namespace Jot.Tests;

public class ContentFileTests
{
    readonly ProjectContentService _content = new(useRecycleBin: false);

    static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    // ----- Reading text -----

    [Fact]
    public void A_text_file_is_read_with_the_time_it_was_written()
    {
        using var project = new Check.TempFolder();
        var path = project.Put("plan.md", "# Plan\n\nwords");

        var read = _content.ReadFile(project.Path, "plan.md");

        Assert.Equal("# Plan\n\nwords", read.Text);
        Assert.Null(read.Error);
        Assert.Equal(File.GetLastWriteTimeUtc(path), read.LastWriteUtc);
    }

    [Fact]
    public void A_file_is_read_from_a_folder()
    {
        using var project = new Check.TempFolder();
        project.Put("house/roof/plan.md", "tiles");

        Assert.Equal("tiles", _content.ReadFile(project.Path, Path.Combine("house", "roof", "plan.md")).Text);
        Assert.Equal("tiles", _content.ReadFile(project.Path, "house/roof/plan.md").Text);
    }

    [Fact]
    public void An_empty_file_reads_as_empty_text()
    {
        using var project = new Check.TempFolder();
        project.Put("empty.txt", "");

        var read = _content.ReadFile(project.Path, "empty.txt");

        Assert.Equal(string.Empty, read.Text);
        Assert.Null(read.Error);
    }

    [Fact]
    public void A_byte_order_mark_is_not_part_of_the_text()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("plan.md", [.. Bom, .. "# Plan"u8]);

        Assert.Equal("# Plan", _content.ReadFile(project.Path, "plan.md").Text);
    }

    [Fact]
    public void Line_endings_are_read_as_they_are()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("plan.md", "a\r\nb\nc\r"u8.ToArray());

        Assert.Equal("a\r\nb\nc\r", _content.ReadFile(project.Path, "plan.md").Text);
    }

    [Fact]
    public void Letters_are_read_whatever_their_script()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("plan.md", Encoding.UTF8.GetBytes("café – 日本語 😀"));

        Assert.Equal("café – 日本語 😀", _content.ReadFile(project.Path, "plan.md").Text);
    }

    [Fact]
    public void A_file_that_is_not_utf8_is_read_as_windows_1252()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("old.txt", [0x63, 0x61, 0x66, 0xE9, 0x20, 0x80]);

        Assert.Equal("café €", _content.ReadFile(project.Path, "old.txt").Text);
    }

    [Fact]
    public void A_file_with_a_zero_byte_is_not_text()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("data.bin", [0x41, 0, 0x42]);

        var read = _content.ReadFile(project.Path, "data.bin");

        Assert.Null(read.Text);
        Assert.Equal("This file isn't text, so Jot can't show it.", read.Error);
    }

    [Fact]
    public void A_file_at_the_largest_is_read_and_one_byte_more_is_refused()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("at-limit.txt", new byte[ProjectContentService.MaxViewableBytes].Select(_ => (byte)'a').ToArray());
        project.PutBytes("over.txt", new byte[ProjectContentService.MaxViewableBytes + 1].Select(_ => (byte)'a').ToArray());

        Assert.Equal(ProjectContentService.MaxViewableBytes, _content.ReadFile(project.Path, "at-limit.txt").Text!.Length);

        var over = _content.ReadFile(project.Path, "over.txt");
        Assert.Null(over.Text);
        Assert.Contains("too large to show", over.Error);
        Assert.Contains("512 KB", over.Error);
    }

    [Fact]
    public void A_file_that_has_gone_is_said_to_have_gone()
    {
        using var project = new Check.TempFolder();

        var read = _content.ReadFile(project.Path, "gone.md");

        Assert.Null(read.Text);
        Assert.Contains("no longer exists", read.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../outside.txt")]
    [InlineData("a/../../outside.txt")]
    public void A_file_outside_the_project_or_the_project_itself_is_refused(string path)
    {
        using var parent = new Check.TempFolder();
        var project = Directory.CreateDirectory(parent.Full("project")).FullName;
        parent.Put("outside.txt", "secret");

        var read = _content.ReadFile(project, path);

        Assert.Null(read.Text);
        Assert.Equal("That file is not part of this project.", read.Error);
    }

    [Fact]
    public void A_folder_whose_name_starts_like_the_project_is_not_the_project()
    {
        using var parent = new Check.TempFolder();
        var project = Directory.CreateDirectory(parent.Full("notes")).FullName;
        parent.Put("notes-sibling/x.md", "secret");

        var read = _content.ReadFile(project, Path.Combine("..", "notes-sibling", "x.md"));

        Assert.Null(read.Text);
        Assert.Equal("That file is not part of this project.", read.Error);
    }

    // ----- Reading bytes -----

    [Fact]
    public void A_file_is_read_as_bytes()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("pic.png", [1, 2, 3, 0, 255]);

        var read = _content.ReadBytes(project.Path, "pic.png");

        Assert.Equal([1, 2, 3, 0, 255], read.Data);
        Assert.Null(read.Error);
    }

    [Fact]
    public void A_file_another_program_has_open_can_still_be_read_as_bytes()
    {
        using var project = new Check.TempFolder();
        var path = project.PutBytes("sheet.xlsx", [7, 8, 9]);
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.Equal([7, 8, 9], _content.ReadBytes(project.Path, "sheet.xlsx").Data);
    }

    [Theory]
    [InlineData("gone.png", "no longer exists")]
    [InlineData("", "not part of this project")]
    [InlineData("../x.png", "not part of this project")]
    public void Bytes_that_cannot_be_read_say_why(string path, string reason)
    {
        using var project = new Check.TempFolder();

        var read = _content.ReadBytes(project.Path, path);

        Assert.Null(read.Data);
        Assert.Contains(reason, read.Error);
    }

    // ----- Writing -----

    [Fact]
    public void Text_is_saved_over_the_file_and_the_time_is_given_back()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "old\n");

        var saved = _content.WriteFile(project.Path, "plan.md", "new\n", null);

        Assert.True(saved.Succeeded);
        Assert.False(saved.Conflict);
        Assert.Equal("new\n", project.Get("plan.md"));
        Assert.Equal(File.GetLastWriteTimeUtc(project.Full("plan.md")), saved.LastWriteUtc);
    }

    [Fact]
    public void Saving_keeps_the_line_endings_the_file_had()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("unix.md", "a\nb\n"u8.ToArray());
        project.PutBytes("windows.md", "a\r\nb\r\n"u8.ToArray());

        _content.WriteFile(project.Path, "unix.md", "x\ny\nz", null);
        _content.WriteFile(project.Path, "windows.md", "x\ny\nz", null);

        Assert.Equal("x\ny\nz"u8.ToArray(), File.ReadAllBytes(project.Full("unix.md")));
        Assert.Equal("x\r\ny\r\nz"u8.ToArray(), File.ReadAllBytes(project.Full("windows.md")));
    }

    [Fact]
    public void Saving_a_file_with_no_line_ending_yet_uses_the_systems()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "one line");

        _content.WriteFile(project.Path, "plan.md", "a\nb", null);

        Assert.Equal("a" + Environment.NewLine + "b", project.Get("plan.md"));
    }

    [Fact]
    public void Saving_text_already_in_the_other_ending_does_not_double_it()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("plan.md", "a\r\nb\r\n"u8.ToArray());

        _content.WriteFile(project.Path, "plan.md", "a\r\nb\rc\n", null);

        Assert.Equal("a\r\nb\r\nc\r\n"u8.ToArray(), File.ReadAllBytes(project.Full("plan.md")));
    }

    [Fact]
    public void Saving_keeps_the_byte_order_mark_and_does_not_add_one()
    {
        using var project = new Check.TempFolder();
        project.PutBytes("with.md", [.. Bom, .. "x\n"u8]);
        project.PutBytes("without.md", "x\n"u8.ToArray());

        _content.WriteFile(project.Path, "with.md", "y\n", null);
        _content.WriteFile(project.Path, "without.md", "y\n", null);

        Assert.Equal([.. Bom, .. "y\n"u8], File.ReadAllBytes(project.Full("with.md")));
        Assert.Equal("y\n"u8.ToArray(), File.ReadAllBytes(project.Full("without.md")));
    }

    [Fact]
    public void Saving_writes_any_letter_to_a_utf8_file()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "x");

        _content.WriteFile(project.Path, "plan.md", "日本語 😀 café", null);

        Assert.Equal("日本語 😀 café", _content.ReadFile(project.Path, "plan.md").Text);
    }

    [Fact]
    public void Saving_leaves_no_temporary_file_behind()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "x");

        _content.WriteFile(project.Path, "plan.md", "y", null);

        Assert.Equal(["plan.md"], Directory.GetFileSystemEntries(project.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void A_save_with_the_time_that_was_read_goes_through_and_so_does_the_next()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "one");
        var read = _content.ReadFile(project.Path, "plan.md");

        var first = _content.WriteFile(project.Path, "plan.md", "two", read.LastWriteUtc);
        var second = _content.WriteFile(project.Path, "plan.md", "three", first.LastWriteUtc);

        Assert.True(first.Succeeded && second.Succeeded);
        Assert.Equal("three", project.Get("plan.md"));
    }

    [Fact]
    public void A_file_changed_since_it_was_read_is_not_overwritten()
    {
        using var project = new Check.TempFolder();
        var path = project.Put("plan.md", "one");
        var read = _content.ReadFile(project.Path, "plan.md");
        File.WriteAllText(path, "changed elsewhere");
        File.SetLastWriteTimeUtc(path, read.LastWriteUtc.AddMinutes(5));

        var saved = _content.WriteFile(project.Path, "plan.md", "mine", read.LastWriteUtc);

        Assert.False(saved.Succeeded);
        Assert.True(saved.Conflict);
        Assert.Contains("changed outside Jot", saved.Reason);
        Assert.Equal("changed elsewhere", project.Get("plan.md"));
    }

    [Fact]
    public void Writing_without_a_time_overwrites_whatever_is_there()
    {
        using var project = new Check.TempFolder();
        var path = project.Put("plan.md", "one");
        File.SetLastWriteTimeUtc(path, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(_content.WriteFile(project.Path, "plan.md", "mine", null).Succeeded);
        Assert.Equal("mine", project.Get("plan.md"));
    }

    [Fact]
    public void A_read_only_file_is_not_written()
    {
        using var project = new Check.TempFolder();
        var path = project.Put("plan.md", "one");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var saved = _content.WriteFile(project.Path, "plan.md", "two", null);

            Assert.False(saved.Succeeded);
            Assert.Contains("read-only", saved.Reason);
            Assert.Equal("one", project.Get("plan.md"));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void A_file_that_has_gone_is_not_made_again_by_saving()
    {
        using var project = new Check.TempFolder();

        var saved = _content.WriteFile(project.Path, "gone.md", "text", null);

        Assert.False(saved.Succeeded);
        Assert.Contains("no longer exists", saved.Reason);
        Assert.False(project.Has("gone.md"));
    }

    [Fact]
    public void Text_over_the_largest_is_not_saved()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md", "short");

        var saved = _content.WriteFile(project.Path, "plan.md", new string('a', ProjectContentService.MaxViewableBytes + 1), null);

        Assert.False(saved.Succeeded);
        Assert.Contains("too long to save", saved.Reason);
        Assert.Equal("short", project.Get("plan.md"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../outside.md")]
    public void Nothing_outside_the_project_is_written(string path)
    {
        using var project = new Check.TempFolder();

        var saved = _content.WriteFile(project.Path, path, "text", null);

        Assert.False(saved.Succeeded);
        Assert.Equal("That file is not part of this project.", saved.Reason);
    }

    // ----- Copying out -----

    [Fact]
    public void A_file_is_copied_out_with_its_name_and_the_original_stays()
    {
        using var project = new Check.TempFolder();
        using var downloads = new Check.TempFolder();
        project.PutBytes("quote.pdf", [1, 2, 3]);

        var result = _content.CopyOut(project.Path, "quote.pdf", downloads.Path);

        Assert.True(result.Succeeded);
        Assert.Equal(downloads.Full("quote.pdf"), result.SavedPath);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(downloads.Full("quote.pdf")));
        Assert.True(project.Has("quote.pdf"));
    }

    [Fact]
    public void A_copy_out_gets_a_number_rather_than_replace_a_file()
    {
        using var project = new Check.TempFolder();
        using var downloads = new Check.TempFolder();
        project.PutBytes("quote.pdf", [1]);
        downloads.PutBytes("quote.pdf", [9]);

        var first = _content.CopyOut(project.Path, "quote.pdf", downloads.Path);
        var second = _content.CopyOut(project.Path, "quote.pdf", downloads.Path);

        Assert.Equal(downloads.Full("quote (1).pdf"), first.SavedPath);
        Assert.Equal(downloads.Full("quote (2).pdf"), second.SavedPath);
        Assert.Equal([9], File.ReadAllBytes(downloads.Full("quote.pdf")));
    }

    [Fact]
    public void A_copy_out_makes_the_folder_it_goes_to()
    {
        using var project = new Check.TempFolder();
        using var downloads = new Check.TempFolder();
        project.PutBytes("quote.pdf", [1]);

        var result = _content.CopyOut(project.Path, "quote.pdf", Path.Combine(downloads.Path, "new", "deeper"));

        Assert.True(result.Succeeded);
        Assert.True(File.Exists(Path.Combine(downloads.Path, "new", "deeper", "quote.pdf")));
    }

    [Fact]
    public void A_file_with_no_ending_is_numbered_too()
    {
        using var project = new Check.TempFolder();
        using var downloads = new Check.TempFolder();
        project.PutBytes("README", [1]);
        downloads.PutBytes("README", [2]);

        Assert.Equal(downloads.Full("README (1)"), _content.CopyOut(project.Path, "README", downloads.Path).SavedPath);
    }

    [Theory]
    [InlineData("gone.pdf", "no longer exists")]
    [InlineData("", "not part of this project")]
    [InlineData("../x.pdf", "not part of this project")]
    public void A_copy_out_of_something_that_cannot_be_copied_says_why(string path, string reason)
    {
        using var project = new Check.TempFolder();
        using var downloads = new Check.TempFolder();

        var result = _content.CopyOut(project.Path, path, downloads.Path);

        Assert.False(result.Succeeded);
        Assert.Contains(reason, result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(downloads.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_copy_out_needs_somewhere_to_go(string destination)
    {
        using var project = new Check.TempFolder();
        project.PutBytes("quote.pdf", [1]);

        Assert.Equal("There is no folder to copy it to.", _content.CopyOut(project.Path, "quote.pdf", destination).Reason);
    }

    // ----- Copying into a new folder -----

    [Fact]
    public void A_copy_gets_a_sibling_folder_named_after_the_file()
    {
        using var project = new Check.TempFolder();
        var original = project.PutBytes("quotes/Quote v2.1.PDF", [1, 2, 3]);

        var result = _content.CopyIntoNewFolder(project.Path, Path.GetRelativePath(project.Path, original));

        var folder = Path.Combine(project.Full("quotes"), "Quote v2.1");
        Assert.True(result.Succeeded, result.Reason);
        Assert.Equal(Path.Combine(folder, "Quote v2.1.PDF"), result.SavedPath);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(result.SavedPath!));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(original));
        Assert.True(File.Exists(Path.Combine(folder, "folder.json")));
    }

    [Fact]
    public void A_note_copy_uses_its_file_name_and_keeps_its_pictures()
    {
        using var project = new Check.TempFolder();
        const string note = "# Heading\n\n![](plan.assets/photo.png)";
        project.Put("plan.md", note);
        project.PutBytes("plan.assets/photo.png", [4, 5, 6]);

        var result = _content.CopyIntoNewFolder(project.Path, "plan.md");

        Assert.True(result.Succeeded, result.Reason);
        Assert.Equal(note, project.Get("plan/plan.md"));
        Assert.Equal([4, 5, 6], File.ReadAllBytes(project.Full("plan/plan.assets/photo.png")));
        Assert.True(project.Has("plan.assets/photo.png"));
    }

    [Fact]
    public void A_copy_does_not_write_into_an_existing_folder()
    {
        using var project = new Check.TempFolder();
        project.Put("quote.pdf");
        project.Put("quote/quote.pdf", "existing copy");

        var result = _content.CopyIntoNewFolder(project.Path, "quote.pdf");

        Assert.False(result.Succeeded);
        Assert.Contains("already something named \"quote\"", result.Reason);
        Assert.Equal("existing copy", project.Get("quote/quote.pdf"));
        Assert.False(project.Has("quote/folder.json"));
    }

    // ----- Adding from outside -----

    [Fact]
    public void A_file_is_added_as_a_copy_and_the_original_stays()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var source = outside.PutBytes("quote.pdf", [1, 2, 3]);

        var result = _content.Import(project.Path, "", source);

        Assert.True(result.Succeeded);
        Assert.Equal(project.Full("quote.pdf"), result.SavedPath);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(project.Full("quote.pdf")));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void A_file_is_added_to_the_folder_asked_for()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        project.Put("house/folder.json", "{}");
        var source = outside.PutBytes("quote.pdf", [1]);

        Assert.True(_content.Import(project.Path, "house", source).Succeeded);
        Assert.True(project.Has("house/quote.pdf"));
    }

    [Fact]
    public void A_file_added_twice_is_numbered_and_nothing_is_replaced()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var source = outside.PutBytes("quote.pdf", [1]);
        project.PutBytes("quote.pdf", [9]);

        var first = _content.Import(project.Path, "", source);
        var second = _content.Import(project.Path, "", source);

        Assert.Equal(project.Full("quote (1).pdf"), first.SavedPath);
        Assert.Equal(project.Full("quote (2).pdf"), second.SavedPath);
        Assert.Equal([9], File.ReadAllBytes(project.Full("quote.pdf")));
    }

    [Fact]
    public void Any_kind_of_file_can_be_added()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();

        foreach (var name in new[] { "a.md", "b.png", "c.csv", "d.zip", "noextension", "e.EXE" })
            Assert.True(_content.Import(project.Path, "", outside.PutBytes(name, [1])).Succeeded, name);
    }

    [Fact]
    public void A_hidden_file_is_refused()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();

        var result = _content.Import(project.Path, "", outside.Put(".env", "SECRET=1"));

        Assert.False(result.Succeeded);
        Assert.Contains("starts with a dot", result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(project.Path));
    }

    [Fact]
    public void A_folder_is_refused()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        Directory.CreateDirectory(outside.Full("pictures"));

        var result = _content.Import(project.Path, "", outside.Full("pictures"));

        Assert.False(result.Succeeded);
        Assert.Contains("is a folder", result.Reason);
    }

    [Fact]
    public void A_file_that_is_not_there_is_refused()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();

        var result = _content.Import(project.Path, "", outside.Full("missing.pdf"));

        Assert.False(result.Succeeded);
        Assert.Contains("couldn't be found", result.Reason);
    }

    [Fact]
    public void A_note_over_the_largest_is_refused()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var big = outside.PutBytes("big.md", new byte[ProjectContentService.MaxViewableBytes + 1]);

        var result = _content.Import(project.Path, "", big);

        Assert.False(result.Succeeded);
        Assert.Contains("too large to add", result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(project.Path));
    }

    [Fact]
    public void A_file_is_not_added_outside_the_project_or_to_a_folder_that_has_gone()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var source = outside.PutBytes("quote.pdf", [1]);

        Assert.Equal("That folder is not part of this project.", _content.Import(project.Path, "..", source).Reason);
        Assert.Contains("no longer exists", _content.Import(project.Path, "gone", source).Reason);
    }

    [Fact]
    public void A_note_is_added_with_its_pictures()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var note = outside.Put("plan.md", "![a](plan.assets/a.png)");
        outside.PutBytes("plan.assets/a.png", [1, 2]);
        outside.PutBytes("plan.assets/deeper/b.png", [3]);

        var result = _content.Import(project.Path, "", note);

        Assert.True(result.Succeeded);
        Assert.Equal(project.Full("plan.md"), result.SavedPath);
        Assert.Equal([1, 2], File.ReadAllBytes(project.Full("plan.assets/a.png")));
        Assert.Equal([3], File.ReadAllBytes(project.Full("plan.assets/deeper/b.png")));
        Assert.True(File.Exists(outside.Full("plan.assets/a.png")));
    }

    [Fact]
    public void A_note_is_not_added_when_its_name_or_its_pictures_folder_is_taken()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        var note = outside.Put("plan.md", "new");
        outside.PutBytes("plan.assets/a.png", [1]);

        project.Put("plan.md", "mine");
        var nameTaken = _content.Import(project.Path, "", note);
        File.Delete(project.Full("plan.md"));

        project.PutBytes("plan.assets/other.png", [9]);
        var folderTaken = _content.Import(project.Path, "", note);

        Assert.False(nameTaken.Succeeded);
        Assert.False(folderTaken.Succeeded);
        Assert.Contains("wouldn't show", nameTaken.Reason);
        Assert.False(project.Has("plan.md"));
        Assert.Equal(["other.png"], Directory.GetFiles(project.Full("plan.assets")).Select(Path.GetFileName));
    }

    [Fact]
    public void A_note_with_no_pictures_folder_is_numbered_like_any_file()
    {
        using var project = new Check.TempFolder();
        using var outside = new Check.TempFolder();
        project.Put("plan.md", "mine");

        var result = _content.Import(project.Path, "", outside.Put("plan.md", "new"));

        Assert.Equal(project.Full("plan (1).md"), result.SavedPath);
        Assert.Equal("mine", project.Get("plan.md"));
    }
}
