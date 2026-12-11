namespace Jot.Tests;

public class FileKindTests
{
    // Adding files from outside, and what kind a file is.
    [Fact]
    public void Adding_files_from_outside_and_what_kind_a_file_is()
    {
        {
            foreach (var name in new[] { "a.md", "b.PNG", "c.pdf", "d.xlsx", "e.html", "site.css", "Logo.SVG", "x.gif", "data.json", "a.txt", "archive.zip", "noextension", "tool.exe" })
                Equal($"{name} can be added", true, ProjectContentService.IsImportable(name));

            foreach (var name in new[] { ".hidden.css", ".env", ".gitignore" })
                Equal($"{name} can't be added", false, ProjectContentService.IsImportable(name));

            Equal("a note is a note", FileKind.Note, FileKinds.Of("a.md"));
            Equal("a text file is text", FileKind.Text, FileKinds.Of("A.TXT"));
            foreach (var name in new[] { "data.json", "sheet.csv", "run.log", "style.css", "logo.svg", "archive.zip", "noextension" })
                Equal($"{name} is another kind", FileKind.Other, FileKinds.Of(name));
        }
    }
}
