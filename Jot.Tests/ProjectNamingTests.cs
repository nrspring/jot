namespace Jot.Tests;

public class ProjectNamingTests
{
    [Theory]
    [InlineData("Home Renovation", "home-renovation")]
    [InlineData("  padded  ", "padded")]
    [InlineData("Bob's Q1 & Q2 notes", "bobs-q1-q2-notes")]
    [InlineData("café crème", "cafe-creme")]
    [InlineData("Ünï", "uni")]
    [InlineData("a__b--c  d", "a-b-c-d")]
    [InlineData("---a---", "a")]
    [InlineData("___a_", "a")]
    [InlineData("UPPER", "upper")]
    [InlineData("a.b.c", "abc")]
    [InlineData("tab\tseparated\nlines", "tab-separated-lines")]
    [InlineData("2026 plan", "2026-plan")]
    [InlineData("a/b\\c", "abc")]
    [InlineData("it's", "its")]
    [InlineData("already-standard", "already-standard")]
    public void Normalize_makes_a_folder_name(string typed, string expected) =>
        Assert.Equal(expected, ProjectNaming.Normalize(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("日本語")]
    [InlineData("---")]
    public void Normalize_gives_nothing_when_no_letter_or_number_is_left(string? typed) =>
        Assert.Equal(string.Empty, ProjectNaming.Normalize(typed));

    [Fact]
    public void Normalize_cuts_a_long_name_at_the_longest()
    {
        Assert.Equal(ProjectNaming.MaxFolderNameLength, ProjectNaming.Normalize(new string('a', 200)).Length);
        Assert.Equal(new string('a', 64), ProjectNaming.Normalize(new string('a', 64)));
    }

    [Fact]
    public void Normalize_leaves_no_hyphen_at_the_end_of_a_cut_name()
    {
        // 63 letters, a separator, then more: the cut falls just after the hyphen.
        var name = ProjectNaming.Normalize(new string('a', 63) + " bbb");
        Assert.Equal(new string('a', 63), name);
    }

    [Theory]
    [InlineData("home-renovation", true)]
    [InlineData("a", true)]
    [InlineData("2026", true)]
    [InlineData("Home", false)]
    [InlineData("home renovation", false)]
    [InlineData("a--b", false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("café", false)]
    [InlineData("", false)]
    public void IsStandard_says_whether_a_name_needs_no_rename(string folderName, bool expected) =>
        Assert.Equal(expected, ProjectNaming.IsStandard(folderName));

    [Fact]
    public void An_empty_name_has_a_problem_that_says_what_to_do() =>
        Assert.Equal("Use at least one letter or number.", ProjectNaming.GetProblem(""));

    [Theory]
    [InlineData("con")]
    [InlineData("CON")]
    [InlineData("prn")]
    [InlineData("aux")]
    [InlineData("nul")]
    [InlineData("com1")]
    [InlineData("com9")]
    [InlineData("lpt1")]
    [InlineData("LPT9")]
    public void Names_Windows_keeps_are_a_problem(string name) =>
        Assert.Contains("reserved by Windows", ProjectNaming.GetProblem(name));

    [Theory]
    [InlineData("console")]
    [InlineData("com10")]
    [InlineData("com0")]
    [InlineData("lpt")]
    [InlineData("kitchen")]
    public void Names_that_only_look_like_reserved_ones_are_fine(string name) =>
        Assert.Null(ProjectNaming.GetProblem(name));

    [Theory]
    [InlineData("plugins")]
    [InlineData("Plugins")]
    [InlineData("PLUGINS")]
    public void A_folder_cannot_be_called_plugins(string name) =>
        Assert.Contains("kept for Jot's plugins", ProjectNaming.GetFolderProblem(name));

    [Theory]
    [InlineData("plugin")]
    [InlineData("my-plugins")]
    [InlineData("logs")]
    public void Other_names_are_fine_for_a_folder(string name) =>
        Assert.Null(ProjectNaming.GetFolderProblem(name));

    [Fact]
    public void A_folder_still_gets_the_general_problems_first()
    {
        Assert.Equal("Use at least one letter or number.", ProjectNaming.GetFolderProblem(""));
        Assert.Contains("reserved by Windows", ProjectNaming.GetFolderProblem("nul"));
    }

    [Theory]
    [InlineData("logs")]
    [InlineData("Logs")]
    [InlineData("LOGS")]
    public void A_project_cannot_be_called_logs(string name) =>
        Assert.Contains("kept for Jot's logs", ProjectNaming.GetProjectProblem(name));

    [Fact]
    public void A_project_cannot_be_called_what_a_folder_cannot()
    {
        Assert.Contains("kept for Jot's plugins", ProjectNaming.GetProjectProblem("plugins"));
        Assert.Contains("reserved by Windows", ProjectNaming.GetProjectProblem("com1"));
        Assert.Null(ProjectNaming.GetProjectProblem("garden"));
    }

    [Fact]
    public void The_limits_are_what_the_screens_say()
    {
        Assert.Equal(64, ProjectNaming.MaxFolderNameLength);
        Assert.Equal(100, ProjectNaming.MaxDisplayNameLength);
    }
}
