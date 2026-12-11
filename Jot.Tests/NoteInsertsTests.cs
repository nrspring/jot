namespace Jot.Tests;

public class NoteInsertsTests
{
    // Links and pictures.
    [Fact]
    public void Links_pictures_and_toggles()
    {
        Equal("web address", true, NoteInserts.IsWebAddress(" https://example.com/a "));
        Equal("www", true, NoteInserts.IsWebAddress("www.example.com"));
        Equal("mail", true, NoteInserts.IsWebAddress("someone@example.com"));
        Equal("a note's name", false, NoteInserts.IsWebAddress("Kitchen plan"));
        Equal("a file name", false, NoteInserts.IsWebAddress("quote.pdf"));
        Equal("bare web link", "https://example.com", NoteInserts.WebLink("https://example.com", ""));
        Equal("web link with words", "[the (best) site](https://example.com/a_%28b%29)", NoteInserts.WebLink("https://example.com/a_(b)", "the [best] site"));
        Equal("www with words", "[x](https://www.example.com)", NoteInserts.WebLink("www.example.com", "x"));
        Equal("mail link", "[someone@example.com](mailto:someone@example.com)", NoteInserts.WebLink("someone@example.com", null));
        Equal("note link", "[[Plan]]", NoteInserts.NoteLink("Plan", "Plan"));
        Equal("note link with words", "[[Plan|the - plan]]", NoteInserts.NoteLink("Plan", "the | plan"));
        Equal("a name a note link can't hold", null, NoteInserts.NoteLink("a [b]", null));
        Equal("file beside", "[quote.pdf](quote.pdf)", NoteInserts.FileLink("a/note.md", "a/quote.pdf", ""));
        Equal("file elsewhere", "[Q](../b%20c/My%20quote.pdf)", NoteInserts.FileLink("a/note.md", "b c\\My quote.pdf", "Q"));
        Equal("file below", "[q](d/e.pdf)", NoteInserts.FileLink("note.md", "d/e.pdf", "q"));
        Equal("picture", "![a (1)](x.png)", NoteInserts.Picture("a [1]", "x.png"));

        static string Tasks(params string[] lines) => string.Join('\n', NoteInserts.ToggleChecklist(lines));

        Equal("a line into a task", "- [ ] buy", Tasks("buy"));
        Equal("an empty line", "- [ ] ", Tasks(""));
        Equal("list items get boxes", "* [ ] a\n\n  2. [ ] b\n- [x] c", Tasks("* a", "", "  2. b", "- [x] c"));
        Equal("boxes come off again", "- a\n> - b", Tasks("- [ ] a", "> - [x] b"));
        Equal("highlight", "==words==", NoteInserts.ToggleHighlight("words"));
        Equal("spaces stay outside", " ==words== ", NoteInserts.ToggleHighlight(" words "));
        Equal("highlight off", "words", NoteInserts.ToggleHighlight("==words=="));
        Equal("lines one by one", "- ==a==\n\n==b==", NoteInserts.ToggleHighlight("- a\n\nb"));

        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0];
        byte[] jpg = [0xFF, 0xD8, 0xFF, 0xE0];
        Equal("png", ".png", NoteInserts.PictureExtension(png));
        Equal("jpg", ".jpg", NoteInserts.PictureExtension(jpg));
        Equal("gif", ".gif", NoteInserts.PictureExtension("GIF89a..."u8));
        Equal("webp", ".webp", NoteInserts.PictureExtension("RIFF....WEBPVP8 "u8));
        Equal("not a picture", null, NoteInserts.PictureExtension("hello"u8));
        Equal("text starting BM", null, NoteInserts.PictureExtension("BMW service history, 2026."u8));

        // Saving them, in a project of our own that is taken away again.
        var project = Directory.CreateTempSubdirectory("jot-tests-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(project, "My Note.md"), "# My Note");
            var content = new ProjectContentService();
            Equal("named after its file", "My%20Note.assets/Kitchen-before.jpg", content.SaveImage(project, "My Note.md", jpg, "Kitchen (before).JPEG").RelativeLink);
            Equal("never over another", "My%20Note.assets/Kitchen-before-2.jpg", content.SaveImage(project, "My Note.md", jpg, "Kitchen before.jpg").RelativeLink);
            Equal("the extension is what it is", "My%20Note.assets/photo-1.png", content.SaveImage(project, "My Note.md", png, "photo 1.jpg").RelativeLink);
            Equal("a reserved name", "My%20Note.assets/image-con.png", content.SaveImage(project, "My Note.md", png, "con.png").RelativeLink);
            Equal("pasted", true, content.SaveImage(project, "My Note.md", png).RelativeLink!.StartsWith("My%20Note.assets/image-2"));
            Equal("not a picture is refused", false, content.SaveImage(project, "My Note.md", "hello"u8.ToArray(), "a.png").Succeeded);
            Equal("outside the project is refused", false, content.SaveImage(project, "../other.md", png).Succeeded);
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }
}
