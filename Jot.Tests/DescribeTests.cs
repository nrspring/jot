namespace Jot.Tests;

public class DescribeTests
{
    // One file's entry, without listing the folder.
    [Fact]
    public void One_files_entry_without_listing_the_folder()
    {
        var described = Directory.CreateTempSubdirectory("jot-describe-").FullName;
        try
        {
            var content = new ProjectContentService(useRecycleBin: false);
            Directory.CreateDirectory(Path.Combine(described, "kitchen"));
            File.WriteAllText(Path.Combine(described, "kitchen", "plan.md"), "# Kitchen plan\n\ntext");
            File.WriteAllText(Path.Combine(described, "kitchen", "plain.md"), "no heading");
            File.WriteAllText(Path.Combine(described, "kitchen", "folder.json"), "{ \"Name\": \"The Kitchen\" }");
            File.WriteAllText(Path.Combine(described, "kitchen", "notes.txt"), "x");
            File.WriteAllText(Path.Combine(described, "project.json"), "{ \"Name\": \"Home\" }");
            content.SetStarred(described, "kitchen/plan.md", true);

            string Entry(string path) => content.Describe(described, path) is { } e ? $"{e.Name}|{e.DisplayName}|{e.IsFolder}|{e.IsStarred}" : "none";
            string Listed(string path) => content.List(described, Path.GetDirectoryName(path) ?? string.Empty).Entries
                .Where(x => x.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase))
                .Select(e => $"{e.Name}|{e.DisplayName}|{e.IsFolder}|{e.IsStarred}").FirstOrDefault("none");

            Equal("a note by its heading, starred", "plan.md|Kitchen plan|False|True", Entry(Path.Combine("kitchen", "plan.md")));
            Equal("a note without a heading", "plain.md|plain|False|False", Entry(Path.Combine("kitchen", "plain.md")));
            Equal("another file by its name", "notes.txt|notes.txt|False|False", Entry(Path.Combine("kitchen", "notes.txt")));
            Equal("a folder by its own name", "kitchen|The Kitchen|True|False", Entry("kitchen"));
            foreach (var path in new[] { Path.Combine("kitchen", "plan.md"), Path.Combine("kitchen", "plain.md"), Path.Combine("kitchen", "notes.txt"), "kitchen" })
                Equal($"the same as the listing: {path}", Listed(path), Entry(path));

            Equal("a file that isn't there", "none", Entry(Path.Combine("kitchen", "gone.md")));
            Equal("a settings file isn't listed", "none", Entry(Path.Combine("kitchen", "folder.json")));
            Equal("nor the project's", "none", Entry("project.json"));
            Equal("the project itself", "none", Entry(string.Empty));
            Equal("outside the project", "none", Entry(Path.Combine("..", "elsewhere.md")));
        }
        finally
        {
            Directory.Delete(described, recursive: true);
        }
    }
}
