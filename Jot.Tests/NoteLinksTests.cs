namespace Jot.Tests;

public class NoteLinksTests : IDisposable
{
    readonly Check.TempFolder _project = new();
    readonly ProjectContentService _content = new(useRecycleBin: false);
    readonly NoteLinks _links;

    public NoteLinksTests()
    {
        _project.Put("kitchen/folder.json", "{ \"Name\": \"The Kitchen\" }");
        _project.Put("kitchen/cabinets.md", "# Cabinet layout\n");
        _project.Put("kitchen/plan.pdf", "pdf");
        _project.Put("garden/beds.md", "# Raised beds\n");
        _project.Put("todo.md", "# Todo\n");
        _project.Put("shed/todo.md", "# Todo\n");
        _project.Put("index.md", "no heading here");
        _links = new NoteLinks(_content, _project.Path);
    }

    public void Dispose() => _project.Dispose();

    static string Where(NoteLinks.Target? target) => target?.RelativePath.Replace('\\', '/') ?? "(none)";

    [Theory]
    [InlineData("Cabinet layout", "kitchen/cabinets.md")]
    [InlineData("cabinet LAYOUT", "kitchen/cabinets.md")]
    [InlineData("cabinets", "kitchen/cabinets.md")]
    [InlineData("cabinets.md", "kitchen/cabinets.md")]
    [InlineData("Raised beds", "garden/beds.md")]
    [InlineData("beds", "garden/beds.md")]
    [InlineData("index", "index.md")]
    [InlineData("  Raised beds  ", "garden/beds.md")]
    public void A_note_is_found_by_its_title_or_its_file_name(string name, string expected) =>
        Assert.Equal(expected, Where(_links.Find(name, "")));

    [Theory]
    [InlineData("plan.pdf", "kitchen/plan.pdf")]
    [InlineData("PLAN.PDF", "kitchen/plan.pdf")]
    [InlineData("plan", "kitchen/plan.pdf")]
    public void Another_file_is_found_by_its_file_name(string name, string expected) =>
        Assert.Equal(expected, Where(_links.Find(name, "")));

    [Theory]
    [InlineData("nothing")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("///")]
    [InlineData("Cabinet")]
    [InlineData("layout")]
    [InlineData("kitchen")]
    public void A_name_nothing_has_is_not_found(string name) =>
        Assert.Null(_links.Find(name, ""));

    [Theory]
    [InlineData("kitchen/Cabinet layout")]
    [InlineData("The Kitchen/Cabinet layout")]
    [InlineData("kitchen\\cabinets")]
    [InlineData("the kitchen/cabinets.md")]
    [InlineData("/kitchen//cabinets/")]
    public void The_folders_a_link_names_must_hold_the_note(string name) =>
        Assert.Equal("kitchen/cabinets.md", Where(_links.Find(name, "")));

    [Theory]
    [InlineData("garden/Cabinet layout")]
    [InlineData("kitchen/garden/Cabinet layout")]
    [InlineData("a/b/c/d/Cabinet layout")]
    public void A_folder_that_does_not_hold_the_note_means_it_is_not_found(string name) =>
        Assert.Null(_links.Find(name, ""));

    [Fact]
    public void Of_two_notes_with_one_title_the_one_in_the_nearest_folder_is_used()
    {
        Assert.Equal("shed/todo.md", Where(_links.Find("Todo", "shed")));
        Assert.Equal("todo.md", Where(_links.Find("Todo", "")));
        Assert.Equal("todo.md", Where(_links.Find("Todo", "garden")));
        Assert.Equal("shed/todo.md", Where(_links.Find("Todo", "shed\\")));
    }

    [Fact]
    public void A_folder_in_the_link_says_which_of_two_is_meant()
    {
        Assert.Equal("shed/todo.md", Where(_links.Find("shed/Todo", "")));
        Assert.Equal("shed/todo.md", Where(_links.Find("shed/Todo", "kitchen")));
    }

    [Fact]
    public void A_found_note_says_its_title_and_kind()
    {
        var note = _links.Find("cabinets", "")!;
        var pdf = _links.Find("plan.pdf", "")!;
        var untitled = _links.Find("index", "")!;

        Assert.Equal(("Cabinet layout", FileKind.Note), (note.Title, note.Kind));
        Assert.Equal(("plan.pdf", FileKind.Pdf), (pdf.Title, pdf.Kind));
        Assert.Equal("index", untitled.Title);
    }

    [Theory]
    [InlineData("Note", "Note", null, null)]
    [InlineData("Note#Heading", "Note", "Heading", null)]
    [InlineData("Note|label", "Note", null, "label")]
    [InlineData("Note#Heading|label", "Note", "Heading", "label")]
    [InlineData("  Note  #  Heading  |  label  ", "Note", "Heading", "label")]
    [InlineData("Note#", "Note", null, null)]
    [InlineData("Note|", "Note", null, null)]
    [InlineData("Note#|", "Note", null, null)]
    [InlineData("Note\\|label", "Note", null, "label")]
    [InlineData("a|b|c", "a", null, "b|c")]
    public void A_link_is_split_into_name_heading_and_label(string inner, string name, string? heading, string? label) =>
        Assert.Equal((name, heading, label), _links.Split(inner, ""));

    [Fact]
    public void A_title_with_a_hash_in_it_is_taken_whole_when_there_is_such_a_note()
    {
        _project.Put("notes/numbered.md", "# Test Note #1\n");
        _links.Invalidate();

        Assert.Equal(("Test Note #1", null, null), _links.Split("Test Note #1", ""));
        Assert.Equal(("Test Note #1", null, "label"), _links.Split("Test Note #1|label", ""));

        // With no note by that whole name, the hash starts a heading as usual.
        Assert.Equal(("Test Note", "2", null), _links.Split("Test Note #2", ""));
    }

    [Fact]
    public void Every_note_is_listed_by_title()
    {
        Assert.Equal(["Cabinet layout", "index", "Raised beds", "Todo", "Todo"], _links.Notes().Select(x => x.Title));
    }

    [Fact]
    public void Every_file_is_listed_with_the_notes_first()
    {
        var files = _links.Files();

        Assert.Equal(FileKind.Pdf, files[^1].Kind);
        Assert.All(files.Take(5), x => Assert.Equal(FileKind.Note, x.Kind));
        Assert.Equal(6, files.Count);
    }

    [Fact]
    public void Settings_files_and_hidden_things_are_not_there_to_link_to()
    {
        _project.Put(".hidden.md", "# Hidden");
        _project.Put("kitchen/cabinets.assets/pic.png", "png");
        _project.Put("project.json", "{}");
        _links.Invalidate();

        Assert.Null(_links.Find("Hidden", ""));
        Assert.Null(_links.Find("pic.png", ""));
        Assert.Null(_links.Find("folder.json", ""));
        Assert.Null(_links.Find("project.json", ""));
    }

    [Fact]
    public void What_was_found_is_kept_until_it_is_forgotten()
    {
        Assert.Null(_links.Find("Fresh note", ""));
        _project.Put("fresh.md", "# Fresh note\n");

        Assert.Null(_links.Find("Fresh note", ""));

        _links.Invalidate();
        Assert.Equal("fresh.md", Where(_links.Find("Fresh note", "")));
    }

    [Fact]
    public void A_found_note_says_what_folders_it_is_in_by_name_and_by_title()
    {
        var target = _links.Find("cabinets", "")!;

        var (names, titles) = _links.FoldersOf(target);

        Assert.Equal(["kitchen"], names);
        Assert.Equal(["The Kitchen"], titles);
    }

    [Fact]
    public void A_note_at_the_top_is_in_no_folder()
    {
        var (names, titles) = _links.FoldersOf(_links.Find("index", "")!);

        Assert.Empty(names);
        Assert.Empty(titles);
    }

    [Fact]
    public void A_note_that_is_not_in_the_project_is_in_no_folder()
    {
        var (names, _) = _links.FoldersOf(new NoteLinks.Target("nowhere/x.md", "X", FileKind.Note));

        Assert.Empty(names);
    }

    [Fact]
    public void A_note_is_read_by_its_target()
    {
        Assert.Equal("# Cabinet layout\n", _links.Read(_links.Find("cabinets", "")!));
        Assert.Null(_links.Read(new NoteLinks.Target("gone.md", "Gone", FileKind.Note)));
    }

    [Fact]
    public void Folders_are_followed_down_to_twelve_deep_and_no_further()
    {
        var twelve = string.Join('/', Enumerable.Repeat("d", 12));
        var thirteen = string.Join('/', Enumerable.Repeat("e", 13));
        _project.Put($"{twelve}/reachable.md", "# Reachable\n");
        _project.Put($"{thirteen}/too-deep.md", "# Too deep\n");
        _links.Invalidate();

        Assert.NotNull(_links.Find("Reachable", ""));
        Assert.Null(_links.Find("Too deep", ""));
    }
}
