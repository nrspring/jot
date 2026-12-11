using System.Text.Json;

namespace Jot.Tests;

public class ProjectServiceTests
{
    static string NameIn(string projectFolder) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(projectFolder, "project.json"))).RootElement.GetProperty("Name").GetString()!;

    // ----- Listing projects -----

    [Fact]
    public void There_are_no_projects_until_a_notes_folder_is_chosen()
    {
        using var temp = new Check.TempFolder();
        var settings = new SettingsService(new TestConfig(temp.Path));
        Assert.Empty(new ProjectService(settings).GetProjects());
    }

    [Fact]
    public void An_empty_notes_folder_has_no_projects()
    {
        using var notes = new NotesFolder();
        Assert.Empty(notes.Projects.GetProjects());
    }

    [Fact]
    public void Projects_are_listed_by_their_names_in_any_case()
    {
        using var notes = new NotesFolder();
        notes.Project("zebra", "Zebra crossing");
        notes.Project("apple", "apple pie");
        notes.Project("mango", "Mango");

        Assert.Equal(["apple pie", "Mango", "Zebra crossing"], notes.Projects.GetProjects().Select(x => x.Name));
    }

    [Fact]
    public void A_project_knows_its_folder_and_that_it_is_registered()
    {
        using var notes = new NotesFolder();
        var folder = notes.Project("home-renovation", "Home Renovation");

        var project = Assert.Single(notes.Projects.GetProjects());
        Assert.Equal("Home Renovation", project.Name);
        Assert.Equal("home-renovation", project.FolderName);
        Assert.Equal(folder, project.Path);
        Assert.True(project.IsRegistered);
    }

    [Fact]
    public void A_folder_made_outside_Jot_is_listed_by_its_own_name_and_is_not_registered()
    {
        using var notes = new NotesFolder();
        Directory.CreateDirectory(notes.Full("Home Renovation"));

        var project = Assert.Single(notes.Projects.GetProjects());
        Assert.Equal("Home Renovation", project.Name);
        Assert.False(project.IsRegistered);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{ \"Name\": \"\" }")]
    [InlineData("{ \"Name\": \"   \" }")]
    [InlineData("{ \"Other\": 1 }")]
    public void A_settings_file_that_gives_no_name_still_registers_the_project(string settings)
    {
        using var notes = new NotesFolder();
        notes.Put("garden/project.json", settings);

        var project = Assert.Single(notes.Projects.GetProjects());
        Assert.Equal("garden", project.Name);
        Assert.True(project.IsRegistered);
    }

    [Fact]
    public void Folders_that_are_not_projects_are_left_out()
    {
        using var notes = new NotesFolder();
        notes.Project("real");
        Directory.CreateDirectory(notes.Full(".git"));
        Directory.CreateDirectory(notes.Full("plugins"));
        Directory.CreateDirectory(notes.Full("Plugins2"));
        Directory.CreateDirectory(notes.Full("logs"));
        notes.Put("loose-note.md", "# Not a project");

        Assert.Equal(["Plugins2", "real"], notes.Projects.GetProjects().Select(x => x.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_hidden_folder_is_left_out()
    {
        using var notes = new NotesFolder();
        var hidden = Directory.CreateDirectory(notes.Full("secret"));
        hidden.Attributes |= FileAttributes.Hidden;
        notes.Project("visible");

        Assert.Equal(["visible"], notes.Projects.GetProjects().Select(x => x.Name));
    }

    [Fact]
    public void The_time_of_a_project_ignores_its_own_settings_file()
    {
        using var notes = new NotesFolder();
        var folder = notes.Project("garden");
        var note = notes.Put("garden/beds.md", "# Beds");
        File.SetLastWriteTime(note, new DateTime(2020, 5, 1, 12, 0, 0));
        File.SetLastWriteTime(Path.Combine(folder, "project.json"), new DateTime(2026, 1, 1, 12, 0, 0));

        Assert.Equal(new DateTime(2020, 5, 1, 12, 0, 0), Assert.Single(notes.Projects.GetProjects()).LastModified);
    }

    // ----- Inspecting a folder that might become the notes folder -----

    [Fact]
    public void Inspecting_a_folder_that_is_not_there_finds_nothing()
    {
        using var notes = new NotesFolder();
        Assert.Equal(new ProjectFolderSummary(0, 0), notes.Projects.Inspect(notes.Full("missing")));
    }

    [Fact]
    public void Inspecting_counts_the_folders_and_those_without_settings()
    {
        using var notes = new NotesFolder();
        using var other = new Check.TempFolder();
        other.Put("registered/project.json", "{ \"Name\": \"R\" }");
        other.Put("bare-one/note.md");
        other.Put("bare-two/note.md");
        other.Put(".hidden/x.md");
        other.Put("plugins/x.dll");
        other.Put("logs/jot.log");
        other.Put("file.md");

        Assert.Equal(new ProjectFolderSummary(3, 2), notes.Projects.Inspect(other.Path));
    }

    [Fact]
    public void Inspecting_a_name_that_cannot_be_a_path_finds_nothing()
    {
        using var notes = new NotesFolder();
        Assert.Equal(new ProjectFolderSummary(0, 0), notes.Projects.Inspect("bad\0path"));
    }

    // ----- Creating -----

    [Fact]
    public void A_project_is_made_with_a_folder_and_the_name_as_typed()
    {
        using var notes = new NotesFolder();

        var result = notes.Projects.CreateProject("  Home Renovation  ");

        Assert.True(result.Succeeded);
        Assert.True(Directory.Exists(notes.Full("home-renovation")));
        Assert.Equal("Home Renovation", NameIn(notes.Full("home-renovation")));
    }

    [Fact]
    public void A_new_project_shows_in_the_list()
    {
        using var notes = new NotesFolder();
        notes.Projects.CreateProject("Garden");

        var project = Assert.Single(notes.Projects.GetProjects());
        Assert.Equal(("Garden", "garden", true), (project.Name, project.FolderName, project.IsRegistered));
    }

    [Fact]
    public void A_project_keeps_the_characters_the_folder_drops()
    {
        using var notes = new NotesFolder();
        notes.Projects.CreateProject("Bob's café & Q2");

        Assert.Equal("Bob's café & Q2", NameIn(notes.Full("bobs-cafe-q2")));
    }

    [Fact]
    public void A_project_cannot_be_made_before_a_notes_folder_is_chosen()
    {
        using var temp = new Check.TempFolder();
        var result = new ProjectService(new SettingsService(new TestConfig(temp.Path))).CreateProject("Garden");

        Assert.False(result.Succeeded);
        Assert.Equal("Choose a notes folder first.", result.Reason);
    }

    [Theory]
    [InlineData("", "Use at least one letter or number.")]
    [InlineData("   ", "Use at least one letter or number.")]
    [InlineData("!!!", "Use at least one letter or number.")]
    [InlineData("CON", "reserved by Windows")]
    [InlineData("Plugins", "kept for Jot's plugins")]
    [InlineData("LOGS", "kept for Jot's logs")]
    public void A_name_that_cannot_be_a_project_is_refused_with_a_reason(string name, string reason)
    {
        using var notes = new NotesFolder();

        var result = notes.Projects.CreateProject(name);

        Assert.False(result.Succeeded);
        Assert.Contains(reason, result.Reason);
        Assert.Empty(Directory.GetDirectories(notes.Root));
    }

    [Fact]
    public void A_name_over_the_longest_is_refused()
    {
        using var notes = new NotesFolder();

        var result = notes.Projects.CreateProject(new string('a', 101));

        Assert.False(result.Succeeded);
        Assert.Equal("Keep the name to 100 characters or fewer.", result.Reason);
        Assert.True(notes.Projects.CreateProject(new string('a', 100)).Succeeded);
    }

    [Fact]
    public void A_project_is_not_made_over_something_that_is_there()
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "The old garden");
        notes.Put("shed", "a file");

        var folder = notes.Projects.CreateProject("Garden");
        var file = notes.Projects.CreateProject("Shed");

        Assert.False(folder.Succeeded);
        Assert.Contains("\"garden\" already exists", folder.Reason);
        Assert.False(file.Succeeded);
        Assert.Equal("The old garden", NameIn(notes.Full("garden")));
        Assert.Equal("a file", File.ReadAllText(notes.Full("shed")));
    }

    // ----- Adopting -----

    [Fact]
    public void A_folder_made_outside_Jot_can_be_taken_in_where_it_is()
    {
        using var notes = new NotesFolder();
        notes.Put("Home Renovation/plan.md", "# Plan");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.AdoptProject(project, null);

        Assert.True(result.Succeeded);
        Assert.Equal("Home Renovation", NameIn(notes.Full("Home Renovation")));
        Assert.True(notes.Projects.GetProjects().Single().IsRegistered);
        Assert.True(File.Exists(notes.Full("Home Renovation/plan.md")));
    }

    [Fact]
    public void A_folder_taken_in_under_its_own_name_is_not_renamed()
    {
        using var notes = new NotesFolder();
        notes.Put("Home Renovation/plan.md", "# Plan");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.AdoptProject(project, "Home Renovation");

        Assert.True(result.Succeeded);
        Assert.Equal(["Home Renovation"], Directory.GetDirectories(notes.Root).Select(Path.GetFileName));
        Assert.Equal("Home Renovation", NameIn(notes.Full("Home Renovation")));
    }

    [Fact]
    public void A_folder_is_renamed_to_the_form_of_the_name_given()
    {
        using var notes = new NotesFolder();
        notes.Put("Home Renovation/plan.md", "# Plan");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.AdoptProject(project, "Home  Renovation!");

        Assert.True(result.Succeeded);
        Assert.Equal(["home-renovation"], Directory.GetDirectories(notes.Root).Select(Path.GetFileName));
        Assert.True(File.Exists(notes.Full("home-renovation/plan.md")));
        Assert.Equal("Home Renovation", NameIn(notes.Full("home-renovation")));
    }

    [Fact]
    public void A_folder_already_registered_is_left_as_it_is()
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "My Garden");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.AdoptProject(project, "something-else");

        Assert.True(result.Succeeded);
        Assert.True(Directory.Exists(notes.Full("garden")));
        Assert.False(Directory.Exists(notes.Full("something-else")));
        Assert.Equal("My Garden", NameIn(notes.Full("garden")));
    }

    [Fact]
    public void A_folder_is_not_renamed_to_a_name_that_is_not_allowed()
    {
        using var notes = new NotesFolder();
        notes.Put("Stuff/a.md");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.AdoptProject(project, "con");

        Assert.False(result.Succeeded);
        Assert.Contains("reserved by Windows", result.Reason);
        Assert.True(Directory.Exists(notes.Full("Stuff")));
        Assert.False(File.Exists(notes.Full("Stuff/project.json")));
    }

    [Fact]
    public void A_folder_is_not_renamed_over_another()
    {
        using var notes = new NotesFolder();
        notes.Put("Stuff/a.md");
        notes.Project("stuff-2");
        var project = notes.Projects.GetProjects().Single(x => x.FolderName == "Stuff");

        var result = notes.Projects.AdoptProject(project, "stuff-2");

        Assert.False(result.Succeeded);
        Assert.Contains("already exists", result.Reason);
        Assert.True(File.Exists(notes.Full("Stuff/a.md")));
    }

    [Fact]
    public void A_folder_that_has_gone_cannot_be_taken_in()
    {
        using var notes = new NotesFolder();
        var gone = new ProjectInfo("Gone", "Gone", notes.Full("Gone"), DateTime.Now, false);

        Assert.False(notes.Projects.AdoptProject(gone, null).Succeeded);
    }

    // ----- Renaming -----

    [Fact]
    public void A_project_is_given_a_new_name_and_the_folder_stays()
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "Garden");
        notes.Put("garden/beds.md", "# Beds");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.RenameProject(project, "  The Big Garden ");

        Assert.True(result.Succeeded);
        Assert.Equal("The Big Garden", NameIn(notes.Full("garden")));
        Assert.True(File.Exists(notes.Full("garden/beds.md")));
        Assert.Equal("The Big Garden", notes.Projects.GetProjects().Single().Name);
    }

    [Fact]
    public void Renaming_keeps_everything_else_in_the_settings_file()
    {
        using var notes = new NotesFolder();
        notes.Put("garden/project.json", "{ \"Name\": \"Garden\", \"Starred\": [\"beds.md\"], \"Other\": 7 }");
        var project = notes.Projects.GetProjects().Single();

        notes.Projects.RenameProject(project, "Allotment");

        var root = JsonDocument.Parse(File.ReadAllText(notes.Full("garden/project.json"))).RootElement;
        Assert.Equal("Allotment", root.GetProperty("Name").GetString());
        Assert.Equal("beds.md", root.GetProperty("Starred")[0].GetString());
        Assert.Equal(7, root.GetProperty("Other").GetInt32());
    }

    [Fact]
    public void Renaming_a_project_without_a_settings_file_makes_one()
    {
        using var notes = new NotesFolder();
        Directory.CreateDirectory(notes.Full("garden"));
        var project = notes.Projects.GetProjects().Single();

        Assert.True(notes.Projects.RenameProject(project, "Allotment").Succeeded);
        Assert.Equal("Allotment", NameIn(notes.Full("garden")));
    }

    [Theory]
    [InlineData("", "Give the project a name.")]
    [InlineData("    ", "Give the project a name.")]
    public void A_project_cannot_be_given_no_name(string name, string reason)
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "Garden");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.RenameProject(project, name);

        Assert.Equal((false, reason), (result.Succeeded, result.Reason));
        Assert.Equal("Garden", NameIn(notes.Full("garden")));
    }

    [Fact]
    public void A_project_name_over_the_longest_is_refused()
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "Garden");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.RenameProject(project, new string('b', 101));

        Assert.False(result.Succeeded);
        Assert.Equal("Keep the name to 100 characters or fewer.", result.Reason);
        Assert.Equal("Garden", NameIn(notes.Full("garden")));
    }

    [Fact]
    public void A_settings_file_that_cannot_be_read_is_not_overwritten()
    {
        using var notes = new NotesFolder();
        notes.Put("garden/project.json", "{ half a file");
        var project = notes.Projects.GetProjects().Single();

        var result = notes.Projects.RenameProject(project, "Allotment");

        Assert.False(result.Succeeded);
        Assert.Contains("can't be read", result.Reason);
        Assert.Equal("{ half a file", File.ReadAllText(notes.Full("garden/project.json")));
        Assert.False(File.Exists(notes.Full("garden/project.json.jot-tmp")));
    }

    [Fact]
    public void A_settings_file_that_is_not_an_object_is_not_overwritten()
    {
        using var notes = new NotesFolder();
        notes.Put("garden/project.json", "[1, 2]");
        var project = notes.Projects.GetProjects().Single();

        Assert.False(notes.Projects.RenameProject(project, "Allotment").Succeeded);
        Assert.Equal("[1, 2]", File.ReadAllText(notes.Full("garden/project.json")));
    }

    [Fact]
    public void A_project_whose_folder_has_gone_cannot_be_renamed()
    {
        using var notes = new NotesFolder();
        var gone = new ProjectInfo("Gone", "gone", notes.Full("gone"), DateTime.Now, true);

        var result = notes.Projects.RenameProject(gone, "New");

        Assert.False(result.Succeeded);
        Assert.Equal("The project's folder no longer exists.", result.Reason);
    }

    [Fact]
    public void Renaming_leaves_no_temporary_file_behind()
    {
        using var notes = new NotesFolder();
        notes.Project("garden", "Garden");
        var project = notes.Projects.GetProjects().Single();

        notes.Projects.RenameProject(project, "Allotment");

        Assert.Equal(["project.json"], Directory.GetFiles(notes.Full("garden")).Select(Path.GetFileName));
    }

    [Fact]
    public void The_settings_file_name_is_what_the_content_service_expects() =>
        Assert.Equal("project.json", ProjectService.SettingsFileName);
}
