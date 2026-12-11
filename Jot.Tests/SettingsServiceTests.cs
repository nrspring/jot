using System.Text.Json;

namespace Jot.Tests;

public class SettingsServiceTests : IDisposable
{
    readonly Check.TempFolder _temp = new("jot-settings-");
    readonly TestConfig _config;

    public SettingsServiceTests() => _config = new TestConfig(_temp.Path);

    public void Dispose() => _temp.Dispose();

    SettingsService Fresh()
    {
        var settings = new SettingsService(_config);
        settings.Load();
        return settings;
    }

    // ----- Loading -----

    [Fact]
    public void With_no_settings_file_nothing_is_chosen_yet()
    {
        var settings = Fresh();

        Assert.Null(settings.NotesRoot);
        Assert.False(settings.HasUsableNotesRoot);
        Assert.Equal(10, settings.OutsideChangeCheckSeconds);
    }

    [Theory]
    [InlineData("{ half a file")]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{ \"OutsideChangeCheckSeconds\": \"soon\" }")]
    public void A_damaged_settings_file_is_treated_as_a_first_run(string contents)
    {
        File.WriteAllText(_config.SettingsFilePath, contents);

        var settings = Fresh();

        Assert.Null(settings.NotesRoot);
        Assert.Equal(10, settings.OutsideChangeCheckSeconds);
    }

    [Fact]
    public void A_null_settings_file_is_a_first_run()
    {
        File.WriteAllText(_config.SettingsFilePath, "null");

        Assert.Null(Fresh().NotesRoot);
    }

    [Fact]
    public void A_notes_folder_in_the_file_is_read()
    {
        var notes = Directory.CreateDirectory(_temp.Full("notes")).FullName;
        File.WriteAllText(_config.SettingsFilePath, JsonSerializer.Serialize(new { NotesRoot = notes }));

        var settings = Fresh();

        Assert.Equal(notes, settings.NotesRoot);
        Assert.True(settings.HasUsableNotesRoot);
    }

    [Fact]
    public void A_notes_folder_that_has_gone_is_remembered_but_not_usable()
    {
        var notes = _temp.Full("gone");
        File.WriteAllText(_config.SettingsFilePath, JsonSerializer.Serialize(new { NotesRoot = notes }));

        var settings = Fresh();

        Assert.Equal(notes, settings.NotesRoot);
        Assert.False(settings.HasUsableNotesRoot);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_notes_folder_is_not_usable(string value)
    {
        File.WriteAllText(_config.SettingsFilePath, JsonSerializer.Serialize(new { NotesRoot = value }));

        Assert.False(Fresh().HasUsableNotesRoot);
    }

    [Fact]
    public void Settings_the_file_does_not_know_about_are_ignored()
    {
        File.WriteAllText(_config.SettingsFilePath, "{ \"FromTheFuture\": true, \"OutsideChangeCheckSeconds\": 33 }");

        Assert.Equal(33, Fresh().OutsideChangeCheckSeconds);
    }

    // ----- Choosing the notes folder -----

    [Fact]
    public void A_notes_folder_is_made_when_it_is_missing_and_remembered_across_starts()
    {
        var settings = Fresh();
        var notes = _temp.Full(Path.Combine("new", "notes"));

        var result = settings.SetNotesRoot(notes);

        Assert.True(result.Succeeded);
        Assert.True(Directory.Exists(notes));
        Assert.Equal(notes, Fresh().NotesRoot);
    }

    [Fact]
    public void A_notes_folder_is_kept_by_its_full_path()
    {
        var settings = Fresh();
        var previous = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_temp.Path);
        try
        {
            Assert.True(settings.SetNotesRoot(Path.Combine("relative", "..", "notes")).Succeeded);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }

        Assert.Equal(_temp.Full("notes"), settings.NotesRoot);
    }

    [Fact]
    public void Spaces_around_the_path_are_dropped()
    {
        var settings = Fresh();

        Assert.True(settings.SetNotesRoot("   " + _temp.Full("padded") + "  ").Succeeded);
        Assert.Equal(_temp.Full("padded"), settings.NotesRoot);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public void A_notes_folder_must_be_chosen(string path)
    {
        var settings = Fresh();

        var result = settings.SetNotesRoot(path);

        Assert.Equal((false, "Choose a folder for your notes."), (result.Succeeded, result.Reason));
        Assert.Null(settings.NotesRoot);
        Assert.False(File.Exists(_config.SettingsFilePath));
    }

    [Fact]
    public void A_path_that_is_a_file_cannot_be_the_notes_folder_and_the_old_one_stays()
    {
        var settings = Fresh();
        var good = _temp.Full("good");
        settings.SetNotesRoot(good);
        var file = _temp.Put("a-file.txt");

        var result = settings.SetNotesRoot(file);

        Assert.False(result.Succeeded);
        Assert.StartsWith("Jot can't use that folder", result.Reason);
        Assert.Equal(good, settings.NotesRoot);
        Assert.Equal(good, Fresh().NotesRoot);
    }

    [Fact]
    public void Choosing_a_notes_folder_leaves_no_probe_file_in_it()
    {
        var settings = Fresh();
        var notes = _temp.Full("notes");

        settings.SetNotesRoot(notes);

        Assert.Empty(Directory.GetFileSystemEntries(notes));
    }

    [Fact]
    public void Choosing_a_notes_folder_keeps_the_other_settings()
    {
        var settings = Fresh();
        settings.SetOutsideChangeCheckSeconds(45);

        settings.SetNotesRoot(_temp.Full("notes"));

        Assert.Equal(45, Fresh().OutsideChangeCheckSeconds);
    }

    // ----- Looking for changes -----

    [Theory]
    [InlineData(-5, 2)]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(10, 10)]
    [InlineData(600, 600)]
    [InlineData(601, 600)]
    [InlineData(int.MaxValue, 600)]
    public void The_wait_between_looks_is_kept_between_the_least_and_the_most(int asked, int kept)
    {
        var settings = Fresh();

        Assert.True(settings.SetOutsideChangeCheckSeconds(asked).Succeeded);

        Assert.Equal(kept, settings.OutsideChangeCheckSeconds);
        Assert.Equal(TimeSpan.FromSeconds(kept), settings.OutsideChangeCheckEvery);
        Assert.Equal(kept, Fresh().OutsideChangeCheckSeconds);
    }

    [Fact]
    public void The_limits_are_two_seconds_and_ten_minutes()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), ISettingsService.MinOutsideChangeCheck);
        Assert.Equal(TimeSpan.FromMinutes(10), ISettingsService.MaxOutsideChangeCheck);
    }

    [Fact]
    public void A_wait_that_cannot_be_saved_is_not_taken()
    {
        var settings = Fresh();
        settings.SetOutsideChangeCheckSeconds(30);
        // A folder where the temporary file goes makes every save fail.
        Directory.CreateDirectory(_config.SettingsFilePath + ".tmp");

        var result = settings.SetOutsideChangeCheckSeconds(99);

        Assert.False(result.Succeeded);
        Assert.StartsWith("Jot couldn't save its settings", result.Reason);
        Assert.Equal(30, settings.OutsideChangeCheckSeconds);
    }

    [Fact]
    public void A_notes_folder_that_cannot_be_saved_is_not_taken()
    {
        var settings = Fresh();
        var good = _temp.Full("good");
        settings.SetNotesRoot(good);
        Directory.CreateDirectory(_config.SettingsFilePath + ".tmp");

        var result = settings.SetNotesRoot(_temp.Full("better"));

        Assert.False(result.Succeeded);
        Assert.Equal(good, settings.NotesRoot);
    }

    [Fact]
    public void Saving_makes_the_data_folder_when_it_is_missing()
    {
        var config = new TestConfig(_temp.Full("not/yet/made"));
        var settings = new SettingsService(config);

        Assert.True(settings.SetOutsideChangeCheckSeconds(20).Succeeded);
        Assert.True(File.Exists(config.SettingsFilePath));
    }

    // ----- Export and import -----

    [Fact]
    public void Settings_are_exported_as_readable_json()
    {
        var settings = Fresh();
        settings.SetNotesRoot(_temp.Full("notes"));
        settings.SetOutsideChangeCheckSeconds(25);
        var path = _temp.Full("exported.json");

        Assert.True(settings.Export(path).Succeeded);

        var root = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        Assert.Equal(_temp.Full("notes"), root.GetProperty("NotesRoot").GetString());
        Assert.Equal(25, root.GetProperty("OutsideChangeCheckSeconds").GetInt32());
        Assert.Contains("\n", File.ReadAllText(path));
    }

    [Fact]
    public void Exporting_where_nothing_can_be_written_says_so()
    {
        var settings = Fresh();

        var result = settings.Export(_temp.Full("no/such/folder/out.json"));

        Assert.False(result.Succeeded);
        Assert.StartsWith("Jot couldn't write the file", result.Reason);
    }

    [Fact]
    public void Imported_settings_replace_the_current_ones_and_are_kept()
    {
        var settings = Fresh();
        var first = _temp.Full("first");
        var second = Directory.CreateDirectory(_temp.Full("second")).FullName;
        settings.SetNotesRoot(first);
        var path = _temp.Put("in.json", JsonSerializer.Serialize(new { NotesRoot = second, OutsideChangeCheckSeconds = 77 }));

        var result = settings.Import(path);

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.Equal(second, settings.NotesRoot);
        Assert.Equal(77, settings.OutsideChangeCheckSeconds);
        Assert.Equal(second, Fresh().NotesRoot);
    }

    [Fact]
    public void An_imported_notes_folder_that_is_not_on_this_computer_is_not_taken_and_the_user_is_told()
    {
        var settings = Fresh();
        var mine = _temp.Full("mine");
        settings.SetNotesRoot(mine);
        var missing = _temp.Full("other-machine");
        var path = _temp.Put("in.json", JsonSerializer.Serialize(new { NotesRoot = missing, OutsideChangeCheckSeconds = 40 }));

        var result = settings.Import(path);

        Assert.True(result.Succeeded);
        Assert.Contains("doesn't exist on this computer", result.Reason);
        Assert.Contains(missing, result.Reason);
        Assert.Equal(mine, settings.NotesRoot);
        Assert.Equal(40, settings.OutsideChangeCheckSeconds);
    }

    [Theory]
    [InlineData("{ \"OutsideChangeCheckSeconds\": 20 }")]
    [InlineData("{ \"NotesRoot\": null }")]
    [InlineData("{ \"NotesRoot\": \"  \" }")]
    public void An_import_with_no_notes_folder_keeps_the_current_one(string contents)
    {
        var settings = Fresh();
        var mine = _temp.Full("mine");
        settings.SetNotesRoot(mine);
        var path = _temp.Put("in.json", contents);

        var result = settings.Import(path);

        Assert.True(result.Succeeded);
        Assert.Null(result.Reason);
        Assert.Equal(mine, settings.NotesRoot);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("[1, 2]")]
    public void A_file_that_is_not_a_settings_file_is_refused_and_nothing_changes(string contents)
    {
        var settings = Fresh();
        var mine = _temp.Full("mine");
        settings.SetNotesRoot(mine);
        settings.SetOutsideChangeCheckSeconds(33);
        var path = _temp.Put("in.json", contents);

        var result = settings.Import(path);

        Assert.False(result.Succeeded);
        Assert.Equal("That file isn't a valid Jot settings file.", result.Reason);
        Assert.Equal(mine, settings.NotesRoot);
        Assert.Equal(33, settings.OutsideChangeCheckSeconds);
    }

    [Fact]
    public void A_file_that_is_not_there_cannot_be_imported()
    {
        var result = Fresh().Import(_temp.Full("missing.json"));

        Assert.False(result.Succeeded);
        Assert.StartsWith("Jot couldn't read the file", result.Reason);
    }

    [Fact]
    public void An_import_that_cannot_be_saved_leaves_the_settings_as_they_were()
    {
        var settings = Fresh();
        settings.SetOutsideChangeCheckSeconds(33);
        var path = _temp.Put("in.json", "{ \"OutsideChangeCheckSeconds\": 90 }");
        Directory.CreateDirectory(_config.SettingsFilePath + ".tmp");

        var result = settings.Import(path);

        Assert.False(result.Succeeded);
        Assert.Equal(33, settings.OutsideChangeCheckSeconds);
    }

    [Fact]
    public void Exported_settings_can_be_imported_again_unchanged()
    {
        var settings = Fresh();
        settings.SetNotesRoot(_temp.Full("notes"));
        settings.SetOutsideChangeCheckSeconds(61);
        var path = _temp.Full("round.json");
        settings.Export(path);

        var other = new SettingsService(new TestConfig(_temp.Full("other-data")));
        other.Import(path);

        Assert.Equal(settings.NotesRoot, other.NotesRoot);
        Assert.Equal(61, other.OutsideChangeCheckSeconds);
    }

    // ----- Saving whole -----

    [Fact]
    public void A_save_leaves_no_temporary_file()
    {
        var settings = Fresh();

        settings.SetNotesRoot(_temp.Full("notes"));
        settings.SetOutsideChangeCheckSeconds(15);

        Assert.False(File.Exists(_config.SettingsFilePath + ".tmp"));
    }
}
