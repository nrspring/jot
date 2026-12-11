namespace Jot.Tests;

public class DeleteTests
{
    // Deleting.
    [Fact]
    public void Deleting()
    {
        var doomed = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            // For good rather than to the Recycle Bin, which tests have no business filling.
            var content = new ProjectContentService(useRecycleBin: false);
            var notes = Path.Combine(doomed, "project");
            void Make(string path, string text = "x")
            {
                var full = Path.Combine(notes, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, text);
            }

            bool Has(string path) => File.Exists(Path.Combine(notes, path)) || Directory.Exists(Path.Combine(notes, path));
            bool Starred(string path) => File.ReadAllText(Path.Combine(notes, "project.json")).Contains($"\"{path}\"");

            Make("project.json", "{ \"Name\": \"Project\" }");
            Make("plan.md");
            Make("plan.assets/photo.png");
            Make("plan.assets/more/drawing.png");
            Make("other.md");
            Make("other.assets/kept.png");
            Make(".trash/plan.assets/old.png");
            Make("plan.pdf");
            Make("kitchen/folder.json", "{}");
            Make("kitchen/quote.md");
            Make("kitchen/quote.assets/a.png");
            Make("kitchen/sink.pdf");
            Make("kitchen/ideas/folder.json", "{}");
            Make("kitchen/ideas/tiles.md");
            Make("kitchen-two/stays.md");
            Make("attic/box.md");
            content.SetStarred(notes, "kitchen", true);
            content.SetStarred(notes, "kitchen/ideas", true);
            content.SetStarred(notes, "kitchen-two", true);
            content.SetStarred(notes, "plan.md", true);
            content.SetStarred(notes, "kitchen/ideas/tiles.md", true);
            content.SetStarred(notes, "kitchen-two/stays.md", true);

            var preview = content.PreviewDelete(notes, "plan.md");
            Equal("a note's preview names its pictures folder", "plan.assets 2", $"{preview.AssetsFolder} {preview.Pictures}");
            Equal("and says they can't be got back", false, preview.ToRecycleBin);
            preview = content.PreviewDelete(notes, "kitchen");
            Equal("a folder's preview counts what is in it", "True 3 1 1", $"{preview.IsFolder} {preview.Files} {preview.Folders} {preview.Pictures}");
            Equal("a file with a note's name takes no folder", null, content.PreviewDelete(notes, "plan.pdf").AssetsFolder);
            Equal("looking deletes nothing", true, Has("plan.md") && Has("plan.assets") && Has("kitchen/ideas/tiles.md"));

            content.Delete(notes, "plan.pdf");
            Equal("a file that isn't a note goes alone", true, !Has("plan.pdf") && Has("plan.md") && Has("plan.assets/photo.png"));

            var result = content.Delete(notes, "plan.md");
            Equal("a note is deleted", "True ", $"{result.Succeeded} {result.Reason}");
            Equal("with its pictures folder", false, Has("plan.md") || Has("plan.assets"));
            Equal("and no other note's", true, Has("other.md") && Has("other.assets/kept.png"));
            Equal("pictures already in the trash wait there", true, Has(".trash/plan.assets/old.png"));
            Equal("its star goes too", false, Starred("plan.md"));

            result = content.Delete(notes, "kitchen");
            Equal("a folder is deleted with everything in it", true, result.Succeeded && !Has("kitchen"));
            Equal("the stars of what was in it go", false, Starred("kitchen/ideas/tiles.md") || Starred("kitchen/ideas"));
            Equal("and the folder's own", false, Starred("kitchen"));
            Equal("a folder with a like name is left alone", true, Has("kitchen-two/stays.md") && Starred("kitchen-two/stays.md"));
            Equal("another folder keeps its star", true, Starred("kitchen-two"));
            Equal("a starred folder is listed first", "kitchen-two True", content.List(notes, "").Entries.Select(x => $"{x.Name} {x.IsStarred}").First());

            content.Move(notes, "kitchen-two", "attic");
            Equal("a folder's star moves with it", true, Starred("attic/kitchen-two") && !Starred("kitchen-two"));
            Equal("and so do those inside it", true, Starred("attic/kitchen-two/stays.md"));
            content.SetStarred(notes, "attic/kitchen-two", false);
            Equal("a folder's star can be taken away, leaving those inside", true, !Starred("attic/kitchen-two") && Starred("attic/kitchen-two/stays.md"));

            Make("Loft Space/beam.md");
            content.SetStarred(notes, "Loft Space", true);
            content.SetStarred(notes, "Loft Space/beam.md", true);
            content.AdoptFolder(notes, "Loft Space", "loft-space");
            Equal("stars follow a folder renamed when it is adopted", true, Starred("loft-space") && Starred("loft-space/beam.md"));
            Equal("nothing missing can be starred", false, content.SetStarred(notes, "gone", true).Succeeded);

            Equal("saving what was deleted doesn't make it again", false, content.WriteFile(notes, "plan.md", "typed", null).Succeeded || Has("plan.md"));
            Equal("what has gone is refused", false, content.Delete(notes, "plan.md").Succeeded);
            Equal("the project itself is refused", false, content.Delete(notes, "").Succeeded);
            Equal("outside the project is refused", false, content.Delete(notes, "..").Succeeded);
            Equal("the project's settings are refused", false, content.Delete(notes, "project.json").Succeeded);
            Equal("with a reason in the preview", true, content.PreviewDelete(notes, "project.json").Problem is not null);
            Equal("and all of that is still there", true, Has("project.json") && Has("other.md"));

            // A note whose file is held open stays, and so do its pictures. Only Windows holds a file this way.
            if (OperatingSystem.IsWindows())
            {
                using (new FileStream(Path.Combine(notes, "other.md"), FileMode.Open, FileAccess.Read, FileShare.None))
                    Equal("a note in use is refused", false, content.Delete(notes, "other.md").Succeeded);

                Equal("and keeps its pictures", true, Has("other.md") && Has("other.assets/kept.png"));
            }
        }
        finally
        {
            Directory.Delete(doomed, recursive: true);
        }
    }
}
