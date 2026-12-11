namespace Jot.Tests;

public class LoggingTests
{
    // ----- One log file -----

    [Theory]
    [InlineData("Info", "INFO ")]
    [InlineData("Warning", "WARN ")]
    [InlineData("Error", "ERROR")]
    public void A_line_has_the_time_the_level_and_the_message(string levelName, string label)
    {
        var level = Enum.Parse<LogLevel>(levelName);
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("jot.log"));

        file.Write(level, "something happened");

        var line = File.ReadAllLines(folder.Full("jot.log")).Single();
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}  " + label + "  something happened$", line);
    }

    [Fact]
    public void Lines_are_added_one_after_another()
    {
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("jot.log"));

        file.Write(LogLevel.Info, "first");
        file.Write(LogLevel.Warning, "second");
        file.Write(LogLevel.Error, "third");

        var lines = File.ReadAllLines(folder.Full("jot.log"));
        Assert.Equal(3, lines.Length);
        Assert.EndsWith("first", lines[0]);
        Assert.EndsWith("second", lines[1]);
        Assert.EndsWith("third", lines[2]);
    }

    [Fact]
    public void A_message_over_several_lines_stays_one_line()
    {
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("jot.log"));

        file.Write(LogLevel.Info, "one\r\ntwo\nthree\rfour");

        Assert.EndsWith("one two three four", File.ReadAllLines(folder.Full("jot.log")).Single());
    }

    [Fact]
    public void An_exception_is_written_under_its_line_with_every_line_indented()
    {
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("jot.log"));
        Exception error;
        try
        {
            throw new InvalidOperationException("the disk said no");
        }
        catch (Exception ex)
        {
            error = ex;
        }

        file.Write(LogLevel.Error, "could not save", error);

        var lines = File.ReadAllLines(folder.Full("jot.log"));
        Assert.EndsWith("could not save", lines[0]);
        Assert.True(lines.Length > 1);
        Assert.All(lines.Skip(1), x => Assert.StartsWith("    ", x));
        Assert.Contains("InvalidOperationException", lines[1]);
        Assert.Contains("the disk said no", lines[1]);
    }

    [Fact]
    public void The_folder_is_made_when_it_is_missing()
    {
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("a/b/c/jot.log"));

        file.Write(LogLevel.Info, "hello");

        Assert.True(File.Exists(folder.Full("a/b/c/jot.log")));
    }

    [Fact]
    public void A_big_file_is_set_aside_as_dot_one_and_a_new_one_is_started()
    {
        using var folder = new Check.TempFolder();
        var path = folder.Full("jot.log");
        File.WriteAllText(path, new string('x', 1024 * 1024 + 10));
        var file = new LogFile(() => path);

        file.Write(LogLevel.Info, "after the roll");

        Assert.Equal(1024 * 1024 + 10, new FileInfo(path + ".1").Length);
        var lines = File.ReadAllLines(path);
        Assert.Single(lines);
        Assert.EndsWith("after the roll", lines[0]);
    }

    [Fact]
    public void A_file_under_the_size_is_not_set_aside()
    {
        using var folder = new Check.TempFolder();
        var path = folder.Full("jot.log");
        File.WriteAllText(path, new string('x', 1000));
        var file = new LogFile(() => path);

        file.Write(LogLevel.Info, "more");

        Assert.False(File.Exists(path + ".1"));
        Assert.Contains("more", File.ReadAllText(path));
    }

    [Fact]
    public void An_earlier_dot_one_is_replaced_by_the_next_roll()
    {
        using var folder = new Check.TempFolder();
        var path = folder.Full("jot.log");
        File.WriteAllText(path + ".1", "very old");
        File.WriteAllText(path, new string('y', 1024 * 1024 + 1));
        var file = new LogFile(() => path);

        file.Write(LogLevel.Info, "after");

        Assert.StartsWith("yyyy", File.ReadAllText(path + ".1"));
    }

    [Fact]
    public void A_log_that_cannot_be_written_never_throws()
    {
        using var folder = new Check.TempFolder();
        folder.Put("blocker", "a file where a folder is needed");
        var file = new LogFile(() => folder.Full("blocker/inner/jot.log"));

        var thrown = Record.Exception(() => file.Write(LogLevel.Error, "nowhere to go", new Exception("x")));

        Assert.Null(thrown);
    }

    [Fact]
    public void The_file_follows_where_it_is_told_to_be_now()
    {
        using var folder = new Check.TempFolder();
        var where = folder.Full("one/jot.log");
        var file = new LogFile(() => where);

        file.Write(LogLevel.Info, "here");
        where = folder.Full("two/jot.log");
        file.Write(LogLevel.Info, "there");

        Assert.Contains("here", File.ReadAllText(folder.Full("one/jot.log")));
        Assert.Contains("there", File.ReadAllText(folder.Full("two/jot.log")));
        Assert.Equal(folder.Full("two/jot.log"), file.FilePath);
    }

    [Fact]
    public void Several_threads_writing_at_once_lose_nothing_and_do_not_mix_lines()
    {
        using var folder = new Check.TempFolder();
        var file = new LogFile(() => folder.Full("jot.log"));

        Parallel.For(0, 200, i => file.Write(LogLevel.Info, $"message-{i:000}"));

        var lines = File.ReadAllLines(folder.Full("jot.log"));
        Assert.Equal(200, lines.Length);
        Assert.Equal(200, lines.Select(x => x[(x.IndexOf("message-", StringComparison.Ordinal))..]).Distinct().Count());
    }

    // ----- Where the logs go -----

    [Fact]
    public void The_logs_go_in_the_notes_folder_beside_the_projects()
    {
        using var notes = new NotesFolder();

        var folder = new LogFolder(notes.Config, notes.Settings);

        Assert.Equal(Path.Combine(notes.Root, "logs"), folder.Path);
    }

    [Fact]
    public void Until_there_is_a_notes_folder_the_logs_go_in_the_data_folder()
    {
        using var temp = new Check.TempFolder();
        var config = new TestConfig(temp.Path);
        var settings = new SettingsService(config);

        Assert.Equal(Path.Combine(temp.Path, "logs"), new LogFolder(config, settings).Path);
    }

    [Fact]
    public void A_notes_folder_that_has_gone_sends_the_logs_back_to_the_data_folder()
    {
        using var notes = new NotesFolder();
        var folder = new LogFolder(notes.Config, notes.Settings);
        Directory.Delete(notes.Root, recursive: true);

        Assert.Equal(Path.Combine(notes.Config.DataLocation, "logs"), folder.Path);
    }

    [Fact]
    public void A_changed_notes_folder_moves_the_logs_with_it()
    {
        using var notes = new NotesFolder();
        using var other = new Check.TempFolder();
        var folder = new LogFolder(notes.Config, notes.Settings);

        notes.Settings.SetNotesRoot(other.Path);

        Assert.Equal(Path.Combine(other.Path, "logs"), folder.Path);
    }

    [Theory]
    [InlineData("logs", true)]
    [InlineData("Logs", true)]
    [InlineData("LOGS", true)]
    [InlineData("log", false)]
    [InlineData("logs2", false)]
    [InlineData("", false)]
    public void Only_a_folder_called_logs_in_any_case_holds_logs(string name, bool expected) =>
        Assert.Equal(expected, LogFolder.IsLogsFolder(name));

    // ----- The app's log -----

    [Fact]
    public void The_apps_log_is_jot_dot_log_in_the_logs_folder()
    {
        using var notes = new NotesFolder();
        var log = new AppLog(new LogFolder(notes.Config, notes.Settings));

        Assert.Equal(Path.Combine(notes.Root, "logs", "jot.log"), log.FilePath);
    }

    [Fact]
    public void Each_level_is_written_with_its_own_label()
    {
        using var notes = new NotesFolder();
        var log = new AppLog(new LogFolder(notes.Config, notes.Settings));

        log.Info("a thing happened");
        log.Warning("a thing looked wrong");
        log.Error("a thing failed", new Exception("boom"));

        var text = File.ReadAllText(log.FilePath);
        Assert.Matches(@"INFO\s+a thing happened", text);
        Assert.Matches(@"WARN\s+a thing looked wrong", text);
        Assert.Matches(@"ERROR\s+a thing failed", text);
        Assert.Contains("boom", text);
    }

    [Fact]
    public void An_error_needs_no_exception()
    {
        using var notes = new NotesFolder();
        var log = new AppLog(new LogFolder(notes.Config, notes.Settings));

        log.Error("plain failure");

        Assert.Single(File.ReadAllLines(log.FilePath));
    }

    [Fact]
    public void The_apps_log_moves_when_the_notes_folder_does()
    {
        using var notes = new NotesFolder();
        using var other = new Check.TempFolder();
        var log = new AppLog(new LogFolder(notes.Config, notes.Settings));
        log.Info("first place");

        notes.Settings.SetNotesRoot(other.Path);
        log.Info("second place");

        Assert.Contains("first place", File.ReadAllText(Path.Combine(notes.Root, "logs", "jot.log")));
        Assert.Contains("second place", File.ReadAllText(Path.Combine(other.Path, "logs", "jot.log")));
    }
}
