namespace Jot.Tests;

public class RenameTests
{
    // Renaming folders.
    [Fact]
    public void Renaming_folders()
    {
        var renaming = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            var content = new ProjectContentService(useRecycleBin: false);
            string Full(string path) => Path.Combine(renaming, path);
            void Make(string path, string text = "x")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Full(path))!);
                File.WriteAllText(Full(path), text);
            }

            bool Has(string path) => File.Exists(Full(path)) || Directory.Exists(Full(path));
            bool Starred(string path) => File.ReadAllText(Full("project.json")).Contains($"\"{path}\"");
            string Listed(string folder) => string.Join(';', content.List(renaming, folder).Entries.Select(x => $"{x.Name}={x.DisplayName}"));

            Make("project.json", "{ \"Name\": \"Project\" }");
            Make("house/kitchen/folder.json", "{ \"Name\": \"Kitchen\", \"Other\": 1 }");
            Make("house/kitchen/quote.md", "# Quote");
            Make("house/kitchen/quote.assets/a.png");
            Make("house/kitchen/ideas/tiles.md");
            Make("house/kitchen-two/stays.md");
            Make("house/taken.txt");
            Make("links.md", "[[kitchen/Quote]] [q](house/kitchen/quote.md)");
            content.SetStarred(renaming, "house/kitchen", true);
            content.SetStarred(renaming, "house/kitchen/ideas/tiles.md", true);
            content.SetStarred(renaming, "house/kitchen-two/stays.md", true);
            var written = File.GetLastWriteTimeUtc(Full("house/kitchen/quote.md"));

            var result = content.RenameFolder(renaming, "house/kitchen", "  The Galley! ");
            Equal("a folder is renamed", "True Updated the links in 1 note.", $"{result.Succeeded} {result.Reason}");
            Equal("to a name that follows the rules", true, !Has("house/kitchen") && Has("house/the-galley/ideas/tiles.md") && Has("house/the-galley/quote.assets/a.png"));
            Equal("and is called what was typed", true, Listed("house").Contains("the-galley=The Galley!"));
            Equal("other settings of the folder are kept", true, File.ReadAllText(Full("house/the-galley/folder.json")).Contains("\"Other\": 1"));
            Equal("its star follows", true, Starred("house/the-galley") && !Starred("house/kitchen"));
            Equal("and the stars inside", true, Starred("house/the-galley/ideas/tiles.md"));
            Equal("a folder with a like name keeps its own", true, Starred("house/kitchen-two/stays.md"));
            Equal("what is inside isn't rewritten, so an open note can still be saved", written, File.GetLastWriteTimeUtc(Full("house/the-galley/quote.md")));
            Equal("links to what is in it follow", "[[the-galley/Quote]] [q](house/the-galley/quote.md)", File.ReadAllText(Full("links.md")));

            Equal("only the title changing", true, content.RenameFolder(renaming, "house/the-galley", "the galley").Succeeded);
            Equal("keeps the folder where it is", true, Listed("house").Contains("the-galley=the galley") && Starred("house/the-galley"));

            result = content.RenameFolder(renaming, "house/the-galley", "Kitchen two");
            Equal("another folder's name is refused", "False There is already something named \"kitchen-two\" here.", $"{result.Succeeded} {result.Reason}");
            Make("house/notes", "a file with no ending");
            Equal("and a file's", false, content.RenameFolder(renaming, "house/the-galley", "Notes").Succeeded);
            Equal("a name with no letters or numbers", "Use at least one letter or number.", content.RenameFolder(renaming, "house/the-galley", " !! ").Reason);
            Equal("a name Windows keeps", false, content.RenameFolder(renaming, "house/the-galley", "CON").Succeeded);
            Equal("the plugins folder's name", false, content.RenameFolder(renaming, "house/the-galley", "Plugins").Succeeded);
            Equal("a name too long", false, content.RenameFolder(renaming, "house/the-galley", new string('a', 101)).Succeeded);
            Equal("a refused folder is as it was", true, Listed("house").Contains("the-galley=the galley"));
            Equal("a file isn't renamed this way", false, content.RenameFolder(renaming, "house/taken.txt", "New").Succeeded);
            Equal("nor the project", false, content.RenameFolder(renaming, "", "New").Succeeded);
            Equal("nor anything outside it", false, content.RenameFolder(renaming, "..", "New").Succeeded);
            Equal("nor what has gone", false, content.RenameFolder(renaming, "house/kitchen", "New").Succeeded);

            Make("Recipes/soup.md");
            content.SetStarred(renaming, "Recipes/soup.md", true);
            Equal("a folder made outside Jot can be renamed in case only", true, content.RenameFolder(renaming, "Recipes", "recipes").Succeeded);
            Equal("which changes it on disk", true, new DirectoryInfo(renaming).EnumerateDirectories().Any(x => x.Name == "recipes"));
            Equal("with its star", true, Starred("recipes/soup.md"));

            Make("broken/folder.json", "{ not json");
            Equal("a settings file that can't be read stops it", false, content.RenameFolder(renaming, "broken", "Mended").Succeeded);
            Equal("and is left alone", "{ not json", File.ReadAllText(Full("broken/folder.json")));

            if (OperatingSystem.IsWindows())
            {
                using (new FileStream(Full("house/the-galley/quote.md"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    result = content.RenameFolder(renaming, "house/the-galley", "Scullery");
                    Equal("a folder with a file in use is refused", true, !result.Succeeded && result.Reason!.Contains("open in another program"));
                }

                Equal("and stays", true, Has("house/the-galley/quote.md") && !Has("house/scullery") && Starred("house/the-galley"));
            }
        }
        finally
        {
            Directory.Delete(renaming, recursive: true);
        }
    }

    // Renaming a file.
    [Fact]
    public void Renaming_a_file()
    {
        {
            var named = Path.Combine(Path.GetTempPath(), "jot-tests-" + Guid.NewGuid().ToString("N"));
            var content = new ProjectContentService();
            string Full(string relative) => Path.Combine(named, relative);
            void Put(string relative, string text)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
                File.WriteAllText(Full(relative), text);
            }

            string Get(string relative) => File.ReadAllText(Full(relative)).Replace("\r\n", "\n");

            try
            {
                Put("kitchen/cabinets.md", "# Cabinet layout\n\n![](cabinets.assets/a.png) [plan](plan.pdf)\n");
                Put("kitchen/cabinets.assets/a.png", "png");
                Put("kitchen/plan.pdf", "pdf");
                Put("kitchen/other.md", "# Other\n");
                Put("kitchen/Budget 2026.txt", "figures");
                Put("index.md", "# Index\n\n[c](kitchen/cabinets.md) [p](kitchen/plan.pdf) [[Cabinet layout]]\n");
                Put("folder.json", "{}");

                var result = content.RenameFile(named, "kitchen/plan.pdf", "Floor Plan");
                Equal("a file is renamed, keeping its ending", true, result.Succeeded && File.Exists(Full("kitchen/floor-plan.pdf")) && !File.Exists(Full("kitchen/plan.pdf")));
                Equal("links to it follow", true, Get("index.md").Contains("[p](kitchen/floor-plan.pdf)") && Get("kitchen/cabinets.md").Contains("[plan](floor-plan.pdf)"));
                Equal("and it says so", "Updated the links in 2 notes.", result.Reason);

                result = content.RenameFile(named, "kitchen/floor-plan.pdf", "Layout.PDF");
                Equal("an ending typed on is not counted twice", true, result.Succeeded && File.Exists(Full("kitchen/layout.pdf")));

                result = content.RenameFile(named, "kitchen/cabinets.md", "The Cabinets");
                Equal("a note is renamed", true, result.Succeeded && File.Exists(Full("kitchen/the-cabinets.md")));
                Equal("its pictures go with it", true, Directory.Exists(Full("kitchen/the-cabinets.assets")) && !Directory.Exists(Full("kitchen/cabinets.assets")));
                Equal("so its picture links follow", true, Get("kitchen/the-cabinets.md").Contains("![](the-cabinets.assets/a.png)"));
                Equal("a link to it by its title still leads there", true, Get("index.md").Contains("[[Cabinet layout]]") && Get("index.md").Contains("[c](kitchen/the-cabinets.md)"));

                Equal("a file named already", false, content.RenameFile(named, "kitchen/other.md", "the cabinets").Succeeded);
                Equal("and nothing was changed", true, File.Exists(Full("kitchen/other.md")));
                Equal("the same name does nothing", true, content.RenameFile(named, "kitchen/other.md", "other").Succeeded && File.Exists(Full("kitchen/other.md")));
                Equal("a name with no letters or numbers", "Use at least one letter or number.", content.RenameFile(named, "kitchen/other.md", " !! ").Reason);
                Equal("a name Windows keeps", false, content.RenameFile(named, "kitchen/other.md", "CON").Succeeded);
                Equal("a name too long", false, content.RenameFile(named, "kitchen/other.md", new string('a', 101)).Succeeded);
                Equal("a note can be called plugins", true, content.RenameFile(named, "kitchen/other.md", "Plugins").Succeeded);
                Equal("a folder isn't renamed this way", false, content.RenameFile(named, "kitchen", "Galley").Succeeded);
                Equal("nor the project", false, content.RenameFile(named, "", "New").Succeeded);
                Equal("nor anything outside it", false, content.RenameFile(named, "../x.md", "New").Succeeded);
                Equal("nor what has gone", false, content.RenameFile(named, "kitchen/gone.md", "New").Succeeded);
                Equal("nor the project's settings file", false, content.RenameFile(named, "folder.json", "New").Succeeded);

                // A name that isn't the usual kind, from outside Jot, goes to the usual kind, and in case only too.
                Equal("a name from outside", true, content.RenameFile(named, "kitchen/Budget 2026.txt", "budget 2026").Succeeded && File.Exists(Full("kitchen/budget-2026.txt")));
                Put("kitchen/Notes.md", "# N\n");
                Equal("in case only", true, content.RenameFile(named, "kitchen/Notes.md", "notes").Succeeded
                    && Directory.GetFiles(Full("kitchen"), "notes.md").Select(Path.GetFileName).Contains("notes.md"));
            }
            finally
            {
                Directory.Delete(named, recursive: true);
            }
        }
    }
}
