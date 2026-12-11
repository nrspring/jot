using Jot.App.Support.Services;

namespace Jot.Tests.App;

public class RecentNotesTests : IDisposable
{
    readonly Check.TempFolder _temp = new("jot-recent-");
    readonly RecordingLog _log = new();
    readonly TestConfig _config;
    readonly string _project;

    public RecentNotesTests()
    {
        _config = new TestConfig(_temp.Full("data"));
        _project = Directory.CreateDirectory(_temp.Full("project")).FullName;
    }

    public void Dispose() => _temp.Dispose();

    RecentNotes Notes() => new(_config, _log);

    string Note(string relative)
    {
        var full = Path.Combine(_project, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "# x");
        return relative;
    }

    [Fact]
    public void Nothing_is_recent_to_begin_with() =>
        Assert.Empty(Notes().Latest(10));

    [Fact]
    public void The_newest_file_opened_comes_first()
    {
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "A");
        recent.Opened(_project, Note("b.md"), "B");
        recent.Opened(_project, Note("c.md"), "C");

        Assert.Equal(["C", "B", "A"], recent.Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void A_file_opened_again_moves_to_the_top_and_is_not_listed_twice()
    {
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "A");
        recent.Opened(_project, Note("b.md"), "B");

        recent.Opened(_project, "a.md", "A renamed");

        Assert.Equal(["A renamed", "B"], recent.Latest(10).Select(x => x.Title));
    }

    [Theory]
    [InlineData("SUB/A.MD")]
    [InlineData("sub\\a.md")]
    [InlineData("sub/a.md")]
    public void The_same_file_is_told_by_its_path_in_any_case_and_with_either_slash(string again)
    {
        var recent = Notes();
        recent.Opened(_project, Note("sub/a.md"), "first");

        recent.Opened(_project, again, "second");

        Assert.Equal(["second"], recent.Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void The_same_project_is_told_with_or_without_a_closing_slash()
    {
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "first");

        recent.Opened(_project + Path.DirectorySeparatorChar, "a.md", "second");

        Assert.Single(recent.Latest(10));
    }

    [Fact]
    public void The_same_name_in_two_projects_is_two_files()
    {
        var other = Directory.CreateDirectory(_temp.Full("other")).FullName;
        File.WriteAllText(Path.Combine(other, "a.md"), "x");
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "here");
        recent.Opened(other, "a.md", "there");

        Assert.Equal(["there", "here"], recent.Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void Files_that_have_gone_are_left_out()
    {
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "A");
        recent.Opened(_project, Note("b.md"), "B");
        File.Delete(Path.Combine(_project, "b.md"));

        Assert.Equal(["A"], recent.Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void No_more_than_asked_for_are_given()
    {
        var recent = Notes();
        foreach (var name in new[] { "a", "b", "c", "d" })
            recent.Opened(_project, Note(name + ".md"), name);

        Assert.Equal(["d", "c"], recent.Latest(2).Select(x => x.Title));
        Assert.Empty(recent.Latest(0));
    }

    [Fact]
    public void A_project_can_ask_for_only_its_own_files()
    {
        var other = Directory.CreateDirectory(_temp.Full("other")).FullName;
        File.WriteAllText(Path.Combine(other, "x.md"), "x");
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "mine");
        recent.Opened(other, "x.md", "theirs");

        Assert.Equal(["mine"], recent.Latest(10, _project).Select(x => x.Title));
        Assert.Equal(["theirs", "mine"], recent.Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void An_entry_says_where_the_file_is_and_when_it_was_opened()
    {
        var before = DateTime.Now.AddSeconds(-1);
        var recent = Notes();
        recent.Opened(_project, Note("a.md"), "A");

        var entry = recent.Latest(1).Single();

        Assert.Equal((_project, "a.md", "A"), (entry.ProjectPath, entry.RelativePath, entry.Title));
        Assert.InRange(entry.OpenedAt, before, DateTime.Now.AddSeconds(1));
    }

    [Fact]
    public void Only_the_last_forty_are_remembered()
    {
        var recent = Notes();
        for (var i = 0; i < 55; i++)
            recent.Opened(_project, Note($"n{i:00}.md"), $"N{i:00}");

        var all = recent.Latest(100);

        Assert.Equal(40, all.Count);
        Assert.Equal("N54", all[0].Title);
        Assert.Equal("N15", all[^1].Title);
    }

    [Fact]
    public void The_list_is_kept_for_the_next_start()
    {
        var first = Notes();
        first.Opened(_project, Note("a.md"), "A");
        first.Opened(_project, Note("b.md"), "B");

        var second = Notes();

        Assert.Equal(["B", "A"], second.Latest(10).Select(x => x.Title));
        Assert.True(File.Exists(_temp.Full("data/recent.json")));
    }

    [Fact]
    public void Saving_leaves_no_temporary_file()
    {
        Notes().Opened(_project, Note("a.md"), "A");

        Assert.Equal(["recent.json"], Directory.GetFiles(_temp.Full("data")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1, 2]")]
    public void A_list_that_cannot_be_read_is_an_empty_one_and_is_said_so_in_the_log(string contents)
    {
        _temp.Put("data/recent.json", contents);

        var recent = Notes();

        Assert.Empty(recent.Latest(10));
        Assert.Single(_log.Warnings);
        Assert.Contains("recently opened", _log.Warnings[0]);
    }

    [Fact]
    public void A_list_that_cannot_be_read_is_replaced_by_the_next_file_opened()
    {
        _temp.Put("data/recent.json", "{ broken");
        var recent = Notes();

        recent.Opened(_project, Note("a.md"), "A");

        Assert.Equal(["A"], Notes().Latest(10).Select(x => x.Title));
    }

    [Fact]
    public void A_list_that_cannot_be_saved_does_not_stop_anything_and_is_said_so_in_the_log()
    {
        _temp.Put("data", "a file where the data folder should be");
        var recent = Notes();

        var thrown = Record.Exception(() => recent.Opened(_project, Note("a.md"), "A"));

        Assert.Null(thrown);
        Assert.Single(_log.Warnings);
        Assert.Contains("Couldn't save", _log.Warnings[0]);
        Assert.Equal(["A"], recent.Latest(10).Select(x => x.Title));
    }
}
