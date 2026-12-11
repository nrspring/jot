namespace Jot.Tests;

public class PictureCleanupTests
{
    // Cleaning up pictures that are no longer used.
    [Fact]
    public void Cleaning_up_pictures_no_longer_used()
    {
        var root = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            var kitchen = Path.Combine(root, "kitchen");
            var garden = Path.Combine(root, "garden");

            string Put(string relative, string text = "x")
            {
                var path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
                return path;
            }

            bool Has(string relative) => File.Exists(Path.Combine(root, relative));
            PictureCleanupResult Clean(TimeSpan? age = null, params string[] open) => PictureCleanup.Run(root, [kitchen, garden], open, age ?? TimeSpan.Zero, TimeSpan.FromDays(30));

            Put("kitchen/plan.md", "![a](plan.assets/used.png) <img src=\"plan.assets/html.png\">");
            Put("kitchen/quotes/My Note.md", """
                ![b](My%20Note.assets/spaced%20name.png)
                ![c](My%20Note.assets\slashed.png)
                ![[wiki.png]]
                ![d](My%20Note.assets/under\_score.png)
                """);
            Put("garden/other.md", "![from another project](../kitchen/plan.assets/borrowed.png)");
            Put("garden/page.html", "<img src='other.assets/in-page.png'>");
            foreach (var name in new[] { "used", "html", "borrowed", "open", "unused" })
                Put($"kitchen/plan.assets/{name}.png");

            foreach (var name in new[] { "spaced name.png", "slashed.png", "wiki.png", "under_score.png", "gone.jpg" })
                Put($"kitchen/quotes/My Note.assets/{name}");

            Put("kitchen/plan.assets/sheet.xlsx");
            Put("kitchen/loose.png");
            Put("kitchen/deleted.assets/orphan.png");
            Put("garden/other.assets/in-page.png");

            var result = Clean(TimeSpan.FromHours(1), "![open](plan.assets/open.png)");
            Equal("just added pictures are left", 0, result.Moved.Count);

            result = Clean(null, "![open](plan.assets/open.png)");
            Equal("no problem", null, result.Problem);
            Equal("what is moved", "gone.jpg,orphan.png,unused.png", string.Join(',', result.Moved.Select(Path.GetFileName).Order()));
            Equal("into the trash, folders and all", true, Has("kitchen/.trash/plan.assets/unused.png") && Has("kitchen/.trash/quotes/My Note.assets/gone.jpg"));
            Equal("an emptied folder goes", false, Directory.Exists(Path.Combine(kitchen, "deleted.assets")));
            Equal("what isn't a picture stays", true, Has("kitchen/plan.assets/sheet.xlsx") && Has("kitchen/loose.png"));
            Equal("a second run does nothing", 0, Clean(null, "![open](plan.assets/open.png)").Moved.Count);

            // Put back when something refers to it again.
            Equal("restored for the text", 1, PictureCleanup.Restore(kitchen, "![x](plan.assets/unused.png)").Count);
            Equal("back in place", true, Has("kitchen/plan.assets/unused.png") && !Has("kitchen/.trash/plan.assets/unused.png"));
            Put("kitchen/quotes/again.md", "![y](My%20Note.assets/gone.jpg)");
            Equal("restored by a run", "gone.jpg", string.Join(',', Clean(null, "![open](plan.assets/open.png) ![x](plan.assets/unused.png)").Restored.Select(Path.GetFileName)));

            // A name used by something in the trash isn't given out again.
            Clean(null, "![open](plan.assets/open.png)");
            var saving = new ProjectContentService();
            byte[] picture = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0];
            Equal("not the trashed name", "plan.assets/unused-2.png", saving.SaveImage(kitchen, "plan.md", picture, "unused.png").RelativeLink);

            // Never over something already in the trash, or something in place.
            Put("kitchen/plan.assets/unused.png", "newer");
            Equal("not restored over a file", 0, PictureCleanup.Restore(kitchen, "plan.assets/unused.png").Count);
            Clean(null, "![open](plan.assets/open.png)");
            Equal("both kept", true, Has("kitchen/.trash/plan.assets/unused.png") && Has("kitchen/.trash/plan.assets/unused (earlier).png"));

            // Deleted only after a month in the trash, counted from the day it went in rather than the picture's own date.
            void Date(string relative, int daysAgo) => File.SetLastWriteTimeUtc(Path.Combine(root, relative), DateTime.UtcNow.AddDays(-daysAgo));
            Put("kitchen/old.assets/ancient.png");
            Date("kitchen/old.assets/ancient.png", 400);
            Equal("an old picture goes to the trash first", 0, Clean().Deleted.Count);
            Equal("and stays there", true, Clean().Deleted.Count == 0 && Has("kitchen/.trash/old.assets/ancient.png"));

            Date("kitchen/.trash/old.assets/ancient.png", 29);
            Equal("kept at 29 days", 0, Clean().Deleted.Count);

            Date("kitchen/.trash/old.assets/ancient.png", 31);
            Put("kitchen/.trash/notes.txt");
            Date("kitchen/.trash/notes.txt", 31);
            Put("garden/.trash/deep/er.assets/x.png");
            Date("garden/.trash/deep/er.assets/x.png", 31);
            result = Clean();
            Equal("deleted at 31 days, in every project", "ancient.png,notes.txt,x.png", string.Join(',', result.Deleted.Select(Path.GetFileName).Order()));
            Equal("with the folders left empty", false, Directory.Exists(Path.Combine(kitchen, ".trash", "old.assets")) || Directory.Exists(Path.Combine(garden, ".trash")));

            Put("kitchen/.trash/plan.assets/wanted.png");
            Date("kitchen/.trash/plan.assets/wanted.png", 31);
            result = Clean(null, "![w](plan.assets/wanted.png)");
            Equal("one in use again is put back, not deleted", true, result.Deleted.Count == 0 && Has("kitchen/plan.assets/wanted.png"));

            Put("kitchen/.trash/waiting.png");
            Date("kitchen/.trash/waiting.png", 31);

            // One note that can't be read stops everything.
            Put("kitchen/plan.assets/spare.png");
            using (new FileStream(Path.Combine(kitchen, "plan.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                result = Clean();
                Equal("nothing moved", 0, result.Moved.Count);
                Equal("nothing deleted", true, result.Deleted.Count == 0 && Has("kitchen/.trash/waiting.png"));
                Equal("and says why", true, result.Problem is not null);
            }

            Equal("still there", true, Has("kitchen/plan.assets/spare.png"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
