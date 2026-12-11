namespace Jot.Tests;

public class OutsideChangeTests
{
    // Noticing changes made by other programs.
    [Fact]
    public void Noticing_changes_made_by_other_programs()
    {
        var watched = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            var content = new ProjectContentService();
            string Full(string path) => Path.Combine(watched, path);
            void Make(string path, string text = "x")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Full(path))!);
                File.WriteAllText(Full(path), text);
            }

            Make("project.json", "{ \"Name\": \"Project\" }");
            Make("plan.md", "# Plan");
            Make("quote.pdf");
            Make("kitchen/folder.json", "{ \"Name\": \"Kitchen\" }");
            Make("kitchen/ideas.md", "# Ideas");
            Directory.CreateDirectory(Full("empty"));

            var seen = content.Stamp(watched, "");
            bool Changed()
            {
                var now = content.Stamp(watched, "");
                var changed = now != seen;
                seen = now;
                return changed;
            }

            Equal("nothing happened", false, Changed());
            Make("added.md");
            Equal("a file added", true, Changed());
            File.Move(Full("added.md"), Full("renamed.md"));
            Equal("a file renamed", true, Changed());
            File.Delete(Full("renamed.md"));
            Equal("a file removed", true, Changed());
            Make("plan.md", "# A longer plan");
            Equal("a note written to, which can change its title", true, Changed());
            Make("quote.pdf", "more than before");
            Equal("another file written to doesn't count", false, Changed());
            Make(".hidden");
            Make("plan.md.jot-tmp");
            Make("plan.assets/photo.png");
            Make("plugins/note.txt");
            Equal("nor what the list leaves out", false, Changed());
            Equal("which includes Jot's half-written copies", false, content.List(watched, "").Entries.Any(x => x.Name.EndsWith(".jot-tmp")));
            Make("kitchen/more.md");
            Equal("nor a file further down", false, Changed());
            Make("kitchen/folder.json", "{ \"Name\": \"The kitchen\" }");
            Equal("a folder given a new name", true, Changed());
            Make("empty/first.md");
            Equal("a folder's first file, which gives it an expander", true, Changed());
            Directory.CreateDirectory(Full("new folder"));
            Equal("a folder made outside Jot", true, Changed());
            Equal("looking gives it no settings file", false, File.Exists(Full("new folder/folder.json")));
            content.SetStarred(watched, "plan.md", true);
            Equal("a star", true, Changed());
            Equal("a folder that isn't there", null, content.Stamp(watched, "gone"));
            Equal("outside the project", null, content.Stamp(watched, ".."));

            // A save goes through though the file is being read for a moment.
            var reader = new FileStream(Full("plan.md"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var letGo = Task.Run(() => { Thread.Sleep(50); reader.Dispose(); });
            Equal("saving while it is read", true, content.WriteFile(watched, "plan.md", "# Saved", null).Succeeded);
            letGo.Wait();
        }
        finally
        {
            Directory.Delete(watched, recursive: true);
        }
    }
}
