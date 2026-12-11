using Jot.Plugins.Sample;

namespace Jot.Plugins.Sample.Tests;

public sealed class ActivityPluginTests : IDisposable
{
    sealed class Host : IJotHost
    {
        public List<string> Notified { get; } = [];
        public List<string> Refreshed { get; } = [];

        public string NotesRoot => "";
        public string DataFolder => "";
        public string PluginFolder => "";
        public PluginScope Scope => PluginScope.Root;
        public string ScopePath => "";
        public IPluginLogger Log => throw new NotSupportedException();
        public Version JotVersion => new(1, 0);
        public void Notify(string message) => Notified.Add(message);
        public void RefreshProject() { }
        public void RefreshFolder(string fullPath) => Refreshed.Add(fullPath);
    }

    readonly string _project = Path.Combine(Path.GetTempPath(), "jot-activity-" + Guid.NewGuid().ToString("N"));
    readonly Host _host = new();
    readonly ActivityPlugin _plugin = new();

    public ActivityPluginTests()
    {
        Directory.CreateDirectory(_project);
        _plugin.InitializeAsync(_host, TestContext.Current.CancellationToken).AsTask().Wait();
    }

    public void Dispose() => Directory.Delete(_project, recursive: true);

    string Activity => Path.Combine(_project, "Activity.md");

    string[] Lines() => File.ReadAllLines(Activity);

    NoteArgs Note(string relative) => new("Home", _project, relative, Path.Combine(_project, relative));

    NoteSavingArgs Saving(string relative, bool autosave) => new("Home", _project, relative, Path.Combine(_project, relative), autosave);

    [Fact]
    public void It_has_a_name() =>
        Assert.Equal("Activity log", _plugin.Name);

    [Fact]
    public async Task When_Jot_has_started_it_says_hello_and_reports_nothing()
    {
        var report = await _plugin.JotStartedAsync(new JotStartedArgs(new Version(3, 0), _project), TestContext.Current.CancellationToken);

        Assert.Null(report);
        Assert.Equal(["Hello From Sample Plugin"], _host.Notified);
    }

    [Fact]
    public async Task It_never_objects_to_a_save()
    {
        var veto = await _plugin.NoteSavingAsync(Saving("a.md", autosave: false), TestContext.Current.CancellationToken);

        Assert.Null(veto);
    }

    [Fact]
    public async Task A_note_made_starts_the_Activity_note_with_a_heading_and_a_line()
    {
        var report = await _plugin.NoteCreatedAsync(Note("kitchen.md"), TestContext.Current.CancellationToken);

        var lines = Lines();
        Assert.Equal("# Activity", lines[0]);
        Assert.Equal("", lines[1]);
        Assert.Matches(@"^- \d{4}-\d{2}-\d{2} \d{2}:\d{2}: Created: kitchen\.md$", lines[2]);
        Assert.Equal(3, lines.Length);
        Assert.Equal("Created: added a line to Activity for kitchen.md", report!.What);
    }

    [Fact]
    public async Task Later_notes_add_lines_without_another_heading()
    {
        await _plugin.NoteCreatedAsync(Note("a.md"), TestContext.Current.CancellationToken);
        await _plugin.NoteCreatedAsync(Note("b.md"), TestContext.Current.CancellationToken);

        var lines = Lines();
        Assert.Equal(1, lines.Count(x => x.StartsWith("# ")));
        Assert.EndsWith("Created: a.md", lines[2]);
        Assert.EndsWith("Created: b.md", lines[3]);
    }

    [Fact]
    public async Task The_file_is_written_as_utf8_without_a_byte_order_mark()
    {
        await _plugin.NoteCreatedAsync(Note("café.md"), TestContext.Current.CancellationToken);

        var bytes = File.ReadAllBytes(Activity);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Contains("café.md", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Jot_is_asked_to_look_at_the_folder_again()
    {
        await _plugin.NoteCreatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        Assert.Equal([_project], _host.Refreshed);
    }

    [Fact]
    public async Task A_note_in_a_folder_is_written_with_forward_slashes()
    {
        await _plugin.NoteCreatedAsync(Note(Path.Combine("kitchen", "plans", "a.md")), TestContext.Current.CancellationToken);

        Assert.EndsWith("Created: kitchen/plans/a.md", Lines()[2]);
    }

    [Fact]
    public async Task A_note_that_is_saved_by_hand_is_recorded()
    {
        await _plugin.NoteSavingAsync(Saving("a.md", autosave: false), TestContext.Current.CancellationToken);
        var report = await _plugin.NoteUpdatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Saved: a.md", Lines()[2]);
        Assert.Equal("Saved: added a line to Activity for a.md", report!.What);
    }

    [Fact]
    public async Task A_note_saved_without_the_before_hook_being_seen_is_recorded()
    {
        await _plugin.NoteUpdatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Saved: a.md", Lines()[2]);
    }

    [Fact]
    public async Task An_autosave_is_not_recorded()
    {
        await _plugin.NoteSavingAsync(Saving("a.md", autosave: true), TestContext.Current.CancellationToken);

        var report = await _plugin.NoteUpdatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        Assert.Null(report);
        Assert.False(File.Exists(Activity));
        Assert.Empty(_host.Refreshed);
    }

    [Fact]
    public async Task An_autosave_is_forgotten_once_it_has_happened()
    {
        await _plugin.NoteSavingAsync(Saving("a.md", autosave: true), TestContext.Current.CancellationToken);
        await _plugin.NoteUpdatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        await _plugin.NoteUpdatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Saved: a.md", Lines()[2]);
    }

    [Fact]
    public async Task An_autosave_of_one_note_does_not_hide_the_save_of_another()
    {
        await _plugin.NoteSavingAsync(Saving("a.md", autosave: true), TestContext.Current.CancellationToken);

        await _plugin.NoteUpdatedAsync(Note("b.md"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Saved: b.md", Lines()[2]);
    }

    [Fact]
    public async Task A_renamed_note_says_what_it_was_and_is_now()
    {
        var report = await _plugin.NoteRenamedAsync(new NoteRenamedArgs("Home", _project, "a.md", Path.Combine(_project, "a.md"), "Old", "New"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Renamed \"Old\" to \"New\": a.md", Lines()[2]);
        Assert.Contains("Renamed \"Old\" to \"New\"", report!.What);
    }

    [Theory]
    [InlineData("Activity.md")]
    [InlineData("activity.MD")]
    public async Task The_Activity_note_itself_is_never_recorded(string name)
    {
        var report = await _plugin.NoteUpdatedAsync(Note(name), TestContext.Current.CancellationToken);

        Assert.Null(report);
        Assert.False(File.Exists(Activity));
    }

    [Fact]
    public async Task An_Activity_note_in_a_folder_is_an_ordinary_note()
    {
        Directory.CreateDirectory(Path.Combine(_project, "sub"));

        await _plugin.NoteCreatedAsync(Note(Path.Combine("sub", "Activity.md")), TestContext.Current.CancellationToken);

        Assert.EndsWith("Created: sub/Activity.md", Lines()[2]);
    }

    [Fact]
    public async Task A_log_that_someone_has_open_is_skipped_rather_than_failing()
    {
        await _plugin.NoteCreatedAsync(Note("a.md"), TestContext.Current.CancellationToken);
        var before = File.ReadAllText(Activity);

        using (new FileStream(Activity, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var report = await _plugin.NoteCreatedAsync(Note("b.md"), TestContext.Current.CancellationToken);

            Assert.Null(report);
        }

        Assert.Equal(before, File.ReadAllText(Activity));
    }

    [Fact]
    public async Task A_log_that_someone_else_is_reading_can_still_be_added_to()
    {
        await _plugin.NoteCreatedAsync(Note("a.md"), TestContext.Current.CancellationToken);

        using (new FileStream(Activity, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            await _plugin.NoteCreatedAsync(Note("b.md"), TestContext.Current.CancellationToken);

        Assert.EndsWith("Created: b.md", Lines()[3]);
    }

    [Fact]
    public async Task Many_notes_at_once_each_get_their_line()
    {
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => _plugin.NoteCreatedAsync(Note($"n{i}.md"), TestContext.Current.CancellationToken).AsTask()));

        var lines = Lines();
        Assert.Equal(1, lines.Count(x => x == "# Activity"));
        Assert.Equal(20, lines.Count(x => x.StartsWith("- ")));
    }
}
