using Jot.App.Support.Services;

namespace Jot.Tests.App;

public class SessionStoreTests : IDisposable
{
    readonly Check.TempFolder _temp = new("jot-session-");
    readonly RecordingLog _log = new();
    readonly TestConfig _config;

    public SessionStoreTests() => _config = new TestConfig(_temp.Full("data"));

    public void Dispose() => _temp.Dispose();

    SessionStore Store() => new(_config, _log);

    [Fact]
    public void A_first_start_has_no_session() =>
        Assert.Null(Store().Load());

    [Fact]
    public void A_session_is_kept_exactly_as_it_was_left()
    {
        var saved = new SessionState(
            "C:\\Notes",
            [
                new TabState("home-renovation", "kitchen\\plan.md", ["kitchen", "kitchen\\ideas"], Editing: true),
                new TabState(null),
                new TabState("garden", null, [], false),
            ],
            Selected: 2,
            new WindowPlacement(Maximized: false, Width: 1280.5, Height: 720, X: -20, Y: 40),
            Zoom: 1.25,
            Split: new SplitState(0, 2));

        Store().Save(saved);
        var loaded = Store().Load()!;

        Assert.Equal(saved.NotesRoot, loaded.NotesRoot);
        Assert.Equal(saved.Selected, loaded.Selected);
        Assert.Equal(saved.Window, loaded.Window);
        Assert.Equal(saved.Zoom, loaded.Zoom);
        Assert.Equal(saved.Split, loaded.Split);
        Assert.Equal(3, loaded.Tabs!.Count);
        Assert.Equal(saved.Tabs![0].Project, loaded.Tabs[0].Project);
        Assert.Equal(saved.Tabs[0].Document, loaded.Tabs[0].Document);
        Assert.Equal(saved.Tabs[0].Folders, loaded.Tabs[0].Folders);
        Assert.True(loaded.Tabs[0].Editing);
        Assert.Null(loaded.Tabs[1].Project);
        Assert.False(loaded.Tabs[2].Editing);
    }

    [Fact]
    public void A_session_from_before_split_view_opens_with_one_pane()
    {
        _temp.Put("data/session.json", """{"Tabs":[{"Project":"garden"},{"Project":"house"}],"Selected":1}""");

        var loaded = Store().Load()!;
        Assert.Null(loaded.Split);
        Assert.Equal(1, loaded.Selected);
        Assert.Equal(2, loaded.Tabs!.Count);
    }

    [Fact]
    public void A_session_with_nothing_set_comes_back_the_same()
    {
        Store().Save(new SessionState(null, null, 0, null));

        var loaded = Store().Load()!;

        Assert.Null(loaded.NotesRoot);
        Assert.Null(loaded.Tabs);
        Assert.Null(loaded.Window);
        Assert.Null(loaded.Zoom);
        Assert.Equal(0, loaded.Selected);
    }

    [Fact]
    public void A_maximized_window_is_kept_with_the_size_it_has_when_not_maximized()
    {
        Store().Save(new SessionState("n", [], 0, new WindowPlacement(true, 900, 600, 10, 20)));

        Assert.Equal(new WindowPlacement(true, 900, 600, 10, 20), Store().Load()!.Window);
    }

    [Fact]
    public void The_latest_save_wins()
    {
        var store = Store();
        store.Save(new SessionState("one", [], 0, null));
        store.Save(new SessionState("two", [], 1, null));

        Assert.Equal(("two", 1), (Store().Load()!.NotesRoot, Store().Load()!.Selected));
    }

    [Fact]
    public void Saving_makes_the_data_folder_and_leaves_no_temporary_file()
    {
        Store().Save(new SessionState("n", [], 0, null));

        Assert.Equal(["session.json"], Directory.GetFiles(_temp.Full("data")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[1]")]
    [InlineData("{ \"Selected\": \"two\" }")]
    public void A_session_file_that_cannot_be_read_is_a_fresh_start_and_is_said_so_in_the_log(string contents)
    {
        _temp.Put("data/session.json", contents);

        var loaded = Store().Load();

        Assert.Null(loaded);
        Assert.Single(_log.Warnings);
        Assert.Contains("how Jot was left", _log.Warnings[0]);
    }

    [Fact]
    public void A_session_that_cannot_be_saved_does_not_throw_and_is_said_so_in_the_log()
    {
        _temp.Put("data", "a file where the data folder should be");

        var thrown = Record.Exception(() => Store().Save(new SessionState("n", [], 0, null)));

        Assert.Null(thrown);
        Assert.Single(_log.Warnings);
        Assert.Contains("Couldn't save", _log.Warnings[0]);
    }

    [Fact]
    public void A_null_literal_in_the_file_is_no_session()
    {
        _temp.Put("data/session.json", "null");

        Assert.Null(Store().Load());
    }
}
