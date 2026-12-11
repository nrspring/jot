namespace Jot.Tests;

public class EncodingTests
{
    // Text files that aren't UTF-8 come through a save unchanged.
    [Fact]
    public void Text_files_that_are_not_UTF8_survive_a_save()
    {
        var encoded = Directory.CreateTempSubdirectory("jot-encoding-").FullName;
        try
        {
            var content = new ProjectContentService();
            var windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            var oldBytes = windows1252.GetBytes("café “quoted” €5\r\nsecond line\r\n");
            var oldFile = Path.Combine(encoded, "old.txt");
            File.WriteAllBytes(oldFile, oldBytes);

            Equal("a Windows-1252 file is read with its letters", "café “quoted” €5\r\nsecond line\r\n", content.ReadFile(encoded, "old.txt").Text);

            var read = content.ReadFile(encoded, "old.txt");
            Equal("saved as it was read, nothing changes", true, content.WriteFile(encoded, "old.txt", read.Text!, read.LastWriteUtc).Succeeded);
            Equal("not a byte of it", true, File.ReadAllBytes(oldFile).SequenceEqual(oldBytes));

            content.WriteFile(encoded, "old.txt", "café and more", null);
            Equal("an edit is saved the way the file was", true, File.ReadAllBytes(oldFile).SequenceEqual(windows1252.GetBytes("café and more")));

            var refused = content.WriteFile(encoded, "old.txt", "café \U0001F600", null);
            Equal("a letter it can't hold is refused, not turned into '?'", false, refused.Succeeded);
            Equal("and the file is left as it was", true, File.ReadAllBytes(oldFile).SequenceEqual(windows1252.GetBytes("café and more")));

            File.WriteAllBytes(Path.Combine(encoded, "odd.txt"), [0x61, 0x81, 0x8D, 0x62]);
            var odd = content.ReadFile(encoded, "odd.txt");
            content.WriteFile(encoded, "odd.txt", odd.Text!, odd.LastWriteUtc);
            Equal("bytes with no Windows-1252 letter survive too", true, File.ReadAllBytes(Path.Combine(encoded, "odd.txt")).SequenceEqual(new byte[] { 0x61, 0x81, 0x8D, 0x62 }));

            File.WriteAllText(Path.Combine(encoded, "new.md"), "café\n", new UTF8Encoding(false));
            content.WriteFile(encoded, "new.md", "café \U0001F600\n", null);
            Equal("a UTF-8 file still takes any letter", "café \U0001F600\n", File.ReadAllText(Path.Combine(encoded, "new.md")));

            // Saving again keeps the file's line endings and byte-order mark without reading it back, and a change made by
            // another program in between is noticed.
            var bom = new byte[] { 0xEF, 0xBB, 0xBF };
            var crlf = Path.Combine(encoded, "crlf.md");
            File.WriteAllBytes(crlf, [.. bom, .. Encoding.UTF8.GetBytes("# One\r\nline\r\n")]);
            Equal("a byte-order mark isn't part of the text", "# One\r\nline\r\n", content.ReadFile(encoded, "crlf.md").Text);

            var firstSave = content.WriteFile(encoded, "crlf.md", "# One\nline\nmore\n", null);
            Equal("the first save keeps both", true, File.ReadAllBytes(crlf).SequenceEqual([.. bom, .. Encoding.UTF8.GetBytes("# One\r\nline\r\nmore\r\n")]));
            var secondSave = content.WriteFile(encoded, "crlf.md", "# One\nline\nmore\nand more\né\n", firstSave.LastWriteUtc);
            Equal("so does the next", true, secondSave.Succeeded && File.ReadAllBytes(crlf).SequenceEqual([.. bom, .. Encoding.UTF8.GetBytes("# One\r\nline\r\nmore\r\nand more\r\né\r\n")]));
            Equal("and the time it gives is the file's", File.GetLastWriteTimeUtc(crlf), secondSave.LastWriteUtc);

            File.WriteAllBytes(crlf, Encoding.UTF8.GetBytes("x\ny\n"));
            File.SetLastWriteTimeUtc(crlf, secondSave.LastWriteUtc.AddHours(1));
            content.WriteFile(encoded, "crlf.md", "a\nb\nc\n", null);
            Equal("a file another program rewrote is looked at again", "a\nb\nc\n", File.ReadAllText(crlf));
            Equal("without a mark it didn't have", false, File.ReadAllBytes(crlf).Take(3).SequenceEqual(bom));

            // A file that is no longer UTF-8 once saved is treated as it is now: a letter typed in it is saved as UTF-8.
            File.WriteAllBytes(Path.Combine(encoded, "ascii.txt"), windows1252.GetBytes("café"));
            content.WriteFile(encoded, "ascii.txt", "cafe", null);
            content.WriteFile(encoded, "ascii.txt", "café", null);
            Equal("as before, ASCII-only text is UTF-8 again", true, File.ReadAllBytes(Path.Combine(encoded, "ascii.txt")).SequenceEqual(Encoding.UTF8.GetBytes("café")));
        }
        finally
        {
            Directory.Delete(encoded, recursive: true);
        }
    }
}
