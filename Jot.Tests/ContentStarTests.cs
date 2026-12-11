using System.Text.Json;

namespace Jot.Tests;

public class ContentStarTests
{
    readonly ProjectContentService _content = new(useRecycleBin: false);

    static string[] StarsIn(Check.TempFolder project)
    {
        var path = project.Full("project.json");
        if (!File.Exists(path))
            return [];

        var root = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        return root.TryGetProperty("Starred", out var list) ? list.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
    }

    [Fact]
    public void A_file_is_starred_and_unstarred()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        Assert.True(_content.SetStarred(project.Path, "plan.md", true).Succeeded);
        Assert.Equal(["plan.md"], StarsIn(project));

        Assert.True(_content.SetStarred(project.Path, "plan.md", false).Succeeded);
        Assert.Empty(StarsIn(project));
    }

    [Fact]
    public void Stars_are_written_with_forward_slashes_whatever_the_system()
    {
        using var project = new Check.TempFolder();
        project.Put("house/roof/plan.md");

        _content.SetStarred(project.Path, Path.Combine("house", "roof", "plan.md"), true);

        Assert.Equal(["house/roof/plan.md"], StarsIn(project));
    }

    [Fact]
    public void Starring_twice_is_the_same_as_once()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        _content.SetStarred(project.Path, "plan.md", true);
        _content.SetStarred(project.Path, "plan.md", true);

        Assert.Equal(["plan.md"], StarsIn(project));
    }

    [Fact]
    public void Unstarring_what_was_never_starred_changes_nothing()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        Assert.True(_content.SetStarred(project.Path, "plan.md", false).Succeeded);
        Assert.False(project.Has("project.json"));
    }

    [Fact]
    public void The_stars_are_kept_in_order()
    {
        using var project = new Check.TempFolder();
        foreach (var name in new[] { "c.md", "a.md", "B.md" })
        {
            project.Put(name);
            _content.SetStarred(project.Path, name, true);
        }

        Assert.Equal(["a.md", "B.md", "c.md"], StarsIn(project));
    }

    [Fact]
    public void Starring_keeps_everything_else_in_the_settings_file()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("project.json", "{ \"Name\": \"Home\", \"Other\": [1, 2] }");

        _content.SetStarred(project.Path, "plan.md", true);

        var root = JsonDocument.Parse(project.Get("project.json")).RootElement;
        Assert.Equal("Home", root.GetProperty("Name").GetString());
        Assert.Equal(2, root.GetProperty("Other").GetArrayLength());
        Assert.Equal("plan.md", root.GetProperty("Starred")[0].GetString());
    }

    [Fact]
    public void Taking_off_the_last_star_removes_the_list_but_keeps_the_rest()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("project.json", "{ \"Name\": \"Home\" }");
        _content.SetStarred(project.Path, "plan.md", true);

        _content.SetStarred(project.Path, "plan.md", false);

        Assert.DoesNotContain("Starred", project.Get("project.json"));
        Assert.Contains("\"Name\": \"Home\"", project.Get("project.json"));
    }

    [Fact]
    public void A_folder_can_be_starred()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/a.md");

        Assert.True(_content.SetStarred(project.Path, "kitchen", true).Succeeded);
        Assert.True(_content.List(project.Path, "").Entries.Single().IsStarred);
    }

    [Fact]
    public void Starring_leaves_no_temporary_file_behind()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");

        _content.SetStarred(project.Path, "plan.md", true);

        Assert.DoesNotContain(Directory.GetFiles(project.Path), x => x.EndsWith(".jot-tmp"));
    }

    [Theory]
    [InlineData("gone.md")]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../outside.md")]
    public void What_is_not_there_or_not_in_the_project_cannot_be_starred(string path)
    {
        using var project = new Check.TempFolder();

        var result = _content.SetStarred(project.Path, path, true);

        Assert.False(result.Succeeded);
        Assert.Contains("no longer there", result.Reason);
        Assert.False(project.Has("project.json"));
    }

    [Fact]
    public void A_settings_file_that_cannot_be_read_is_left_alone()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("project.json", "{ broken");

        var result = _content.SetStarred(project.Path, "plan.md", true);

        Assert.False(result.Succeeded);
        Assert.Contains("can't be read", result.Reason);
        Assert.Equal("{ broken", project.Get("project.json"));
    }

    [Fact]
    public void A_star_is_matched_without_regard_to_case_and_slashes()
    {
        using var project = new Check.TempFolder();
        project.Put("Plan.md", "# Plan");
        project.Put("project.json", "{ \"Starred\": [\"PLAN.MD\"] }");

        Assert.True(_content.List(project.Path, "").Entries.Single().IsStarred);
    }

    [Fact]
    public void Odd_entries_in_the_list_of_stars_are_ignored()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("project.json", "{ \"Starred\": [1, null, \"\", \"  \", \"plan.md\", {\"a\":1}] }");

        Assert.True(_content.List(project.Path, "").Entries.Single().IsStarred);
    }

    [Theory]
    [InlineData("{ \"Starred\": \"plan.md\" }")]
    [InlineData("{ \"Starred\": 5 }")]
    [InlineData("[]")]
    [InlineData("not json")]
    public void A_list_of_stars_in_the_wrong_shape_means_none_are_starred(string settings)
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("project.json", settings);

        Assert.False(_content.List(project.Path, "").Entries.Single().IsStarred);
    }

    // ----- The starred files -----

    [Fact]
    public void The_starred_files_are_found_wherever_they_are()
    {
        using var project = new Check.TempFolder();
        project.Put("a.md", "# Alpha");
        project.Put("house/roof/b.md", "# Beta");
        project.Put("c.md", "# Gamma");
        _content.SetStarred(project.Path, "a.md", true);
        _content.SetStarred(project.Path, Path.Combine("house", "roof", "b.md"), true);

        var starred = _content.StarredFiles(project.Path);

        Assert.Equal(["Alpha", "Beta"], starred.Select(x => x.DisplayName));
        Assert.All(starred, x => Assert.True(x.IsStarred));
    }

    [Fact]
    public void Starred_folders_and_things_that_have_gone_are_not_files_to_go_back_to()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/a.md");
        project.Put("real.md");
        project.Put("project.json", "{ \"Starred\": [\"kitchen\", \"gone.md\", \"real.md\", \"../outside.md\", \".hidden.md\"] }");

        Assert.Equal(["real.md"], _content.StarredFiles(project.Path).Select(x => x.Name));
    }

    [Fact]
    public void No_stars_means_no_starred_files()
    {
        using var project = new Check.TempFolder();
        project.Put("a.md");

        Assert.Empty(_content.StarredFiles(project.Path));
    }

    // ----- Moving and deleting what is starred -----

    [Fact]
    public void A_star_follows_a_file_that_is_moved()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("house/folder.json", "{}");
        _content.SetStarred(project.Path, "plan.md", true);

        Assert.True(_content.Move(project.Path, "plan.md", "house").Succeeded);

        Assert.Equal(["house/plan.md"], StarsIn(project));
    }

    [Fact]
    public void A_star_goes_when_what_it_was_on_is_deleted()
    {
        using var project = new Check.TempFolder();
        project.Put("plan.md");
        project.Put("other.md");
        _content.SetStarred(project.Path, "plan.md", true);
        _content.SetStarred(project.Path, "other.md", true);

        Assert.True(_content.Delete(project.Path, "plan.md").Succeeded);

        Assert.Equal(["other.md"], StarsIn(project));
    }

    // ----- Folders made outside Jot -----

    [Fact]
    public void Folders_without_settings_are_found_each_before_the_ones_inside_it()
    {
        using var project = new Check.TempFolder();
        project.Put("beta/inner/x.md");
        project.Put("alpha/x.md");
        project.Put("done/folder.json", "{}");
        project.Put("done/child/x.md");

        var found = _content.FindUnregisteredFolders(project.Path).Select(x => x.RelativePath.Replace('\\', '/'));

        Assert.Equal(["alpha", "beta", "beta/inner", "done/child"], found);
    }

    [Fact]
    public void Hidden_and_picture_folders_are_not_offered_for_adoption()
    {
        using var project = new Check.TempFolder();
        project.Put(".trash/x.md");
        project.Put("plan.assets/a.png");
        project.Put("plugins/x/y.dll");
        project.Put("hidden-inside/.cache/x");
        project.Put("real/x.md");

        var found = _content.FindUnregisteredFolders(project.Path).Select(x => x.RelativePath.Replace('\\', '/'));

        Assert.Equal(["hidden-inside", "real"], found);
    }

    [Fact]
    public void A_project_that_is_not_there_has_no_folders_to_adopt()
    {
        using var project = new Check.TempFolder();

        Assert.Empty(_content.FindUnregisteredFolders(project.Full("gone")));
    }

    [Fact]
    public void An_unregistered_folder_is_described_by_its_own_name()
    {
        using var project = new Check.TempFolder();
        project.Put("Home Stuff/x.md");

        var entry = _content.FindUnregisteredFolders(project.Path).Single();

        Assert.Equal(("Home Stuff", "Home Stuff", true), (entry.Name, entry.DisplayName, entry.IsFolder));
    }

    [Fact]
    public void A_folder_is_adopted_where_it_is_and_keeps_its_name_as_the_title()
    {
        using var project = new Check.TempFolder();
        project.Put("Home Stuff/x.md");

        var result = _content.AdoptFolder(project.Path, "Home Stuff", null);

        Assert.True(result.Succeeded);
        Assert.Equal("Home Stuff", JsonDocument.Parse(project.Get("Home Stuff/folder.json")).RootElement.GetProperty("Name").GetString());
        Assert.Empty(_content.FindUnregisteredFolders(project.Path));
    }

    [Fact]
    public void A_folder_is_adopted_and_renamed_with_its_old_name_as_the_title()
    {
        using var project = new Check.TempFolder();
        project.Put("Home Stuff/x.md");

        var result = _content.AdoptFolder(project.Path, "Home Stuff", "Home Stuff!");

        Assert.True(result.Succeeded);
        Assert.False(project.Has("Home Stuff"));
        Assert.Equal("Home Stuff", JsonDocument.Parse(project.Get("home-stuff/folder.json")).RootElement.GetProperty("Name").GetString());
        Assert.True(project.Has("home-stuff/x.md"));
    }

    [Fact]
    public void Adopting_a_folder_that_is_already_adopted_changes_nothing()
    {
        using var project = new Check.TempFolder();
        project.Put("kitchen/folder.json", "{ \"Name\": \"The Kitchen\" }");

        var result = _content.AdoptFolder(project.Path, "kitchen", "something-else");

        Assert.True(result.Succeeded);
        Assert.True(project.Has("kitchen"));
        Assert.Contains("The Kitchen", project.Get("kitchen/folder.json"));
    }

    [Fact]
    public void A_folder_is_not_adopted_under_a_name_that_is_not_allowed_or_is_taken()
    {
        using var project = new Check.TempFolder();
        project.Put("Stuff/x.md");
        project.Put("taken/x.md");

        var reserved = _content.AdoptFolder(project.Path, "Stuff", "con");
        var plugins = _content.AdoptFolder(project.Path, "Stuff", "Plugins");
        var taken = _content.AdoptFolder(project.Path, "Stuff", "taken");

        Assert.Contains("reserved by Windows", reserved.Reason);
        Assert.Contains("kept for Jot's plugins", plugins.Reason);
        Assert.Contains("already exists", taken.Reason);
        Assert.True(project.Has("Stuff/x.md"));
        Assert.False(project.Has("Stuff/folder.json"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../outside")]
    public void The_project_itself_and_what_is_outside_it_are_not_adopted(string path)
    {
        using var project = new Check.TempFolder();

        var result = _content.AdoptFolder(project.Path, path, null);

        Assert.False(result.Succeeded);
        Assert.Equal("That folder is not part of this project.", result.Reason);
    }

    [Fact]
    public void A_folder_that_has_gone_is_not_adopted()
    {
        using var project = new Check.TempFolder();

        Assert.Contains("no longer exists", _content.AdoptFolder(project.Path, "gone", null).Reason);
    }

    [Fact]
    public void A_star_on_a_folder_follows_it_when_it_is_adopted_under_a_new_name()
    {
        using var project = new Check.TempFolder();
        project.Put("Home Stuff/x.md");
        _content.SetStarred(project.Path, "Home Stuff", true);
        _content.SetStarred(project.Path, "Home Stuff/x.md", true);

        _content.AdoptFolder(project.Path, "Home Stuff", "home-stuff");

        Assert.Equal(["home-stuff", "home-stuff/x.md"], StarsIn(project));
    }
}
