using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Jot.Plugins.Zip;

namespace Jot.Plugins.Zip.Tests;

public class ZipFilePluginTests
{
    readonly ZipFilePlugin _plugin = new();

    /// <summary>An archive with an entry for each name given; a name ending in "/" is a folder. A file holds its own name.</summary>
    static byte[] Archive(params string[] names) => Archive(names.Select(x => (x, x.EndsWith('/') ? "" : x)).ToArray());

    static byte[] Archive(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                entry.LastWriteTime = new DateTimeOffset(2024, 3, 9, 14, 5, 0, TimeSpan.Zero);
                using var writer = entry.Open();
                writer.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return stream.ToArray();
    }

    string View(byte[] content, string name = "files.zip") =>
        _plugin.ViewAsync(new ViewFileArgs(".zip", name, content, "Home", "C:\\Home", ""), TestContext.Current.CancellationToken).AsTask().Result;

    /// <summary>The names on the page in the order shown, folders and files together.</summary>
    static List<string> Names(string page) =>
        Regex.Matches(page, "<span class=\"n\" title=\"([^\"]*)\">").Select(x => x.Groups[1].Value).ToList();

    // ----- What the plugin says about itself -----

    [Fact]
    public void It_has_a_name_and_shows_zip_files()
    {
        Assert.Equal("Zip archives", _plugin.Name);
        Assert.Equal([".zip"], _plugin.Extensions);
    }

    // ----- Showing an archive -----

    [Fact]
    public void A_page_is_a_whole_document_titled_with_the_file_name_encoded()
    {
        var page = View(Archive("a.txt"), "Q&A <1>.zip");

        Assert.StartsWith("<!DOCTYPE html>", page);
        Assert.Contains("<title>Q&amp;A &lt;1&gt;.zip</title>", page);
        Assert.EndsWith("</html>\n", page);
    }

    [Fact]
    public void Files_are_listed_with_their_sizes_and_dates()
    {
        var page = View(Archive(("hello.txt", new string('x', 1536))));

        Assert.Contains("hello.txt", page);
        Assert.Contains("1.5 KB", page);
        Assert.Contains("2024-03-09 14:05", page);
        Assert.Contains("1 file ·", page);
    }

    [Fact]
    public void Folders_come_before_files_and_each_is_in_order_of_name_without_regard_to_case()
    {
        var page = View(Archive("zeta.txt", "Alpha.txt", "beta.txt", "src/main.cs", "Docs/readme.md"));

        Assert.Equal(["Docs", "readme.md", "src", "main.cs", "Alpha.txt", "beta.txt", "zeta.txt"], Names(page));
    }

    [Fact]
    public void A_folder_is_shown_for_a_path_without_an_entry_of_its_own()
    {
        var page = View(Archive("a/b/c.txt"));

        Assert.Equal(["a", "b", "c.txt"], Names(page));
        Assert.Equal(2, Regex.Matches(page, "<details").Count);
    }

    [Fact]
    public void A_folder_entry_and_the_files_in_it_are_one_folder_and_an_empty_folder_is_shown()
    {
        var page = View(Archive("docs/", "docs/a.txt", "empty/"));

        Assert.Equal(["docs", "a.txt", "empty"], Names(page));
    }

    [Fact]
    public void A_folder_shows_the_size_of_everything_in_it_and_how_many_files()
    {
        var page = View(Archive(("d/a.bin", new string('a', 1000)), ("d/e/b.bin", new string('b', 2000)), ("c.bin", "z")));

        // The folder "d" has 3,000 bytes below it, in 2 files; "e" has 2,000 in 1.
        Assert.Matches("<summary[^>]*><span class=\"n\" title=\"d\">.*?<em>2 files</em></span><span>2.9 KB</span>", page);
        Assert.Matches("title=\"e\">.*?<em>1 file</em></span><span>2 KB</span>", page);
        Assert.Contains("3 files in 2 folders", page);
    }

    [Fact]
    public void The_depth_of_each_row_is_set_so_the_tree_is_indented()
    {
        var page = View(Archive("a/b/c.txt", "top.txt"));

        Assert.Contains("<summary style=\"--d:0\">", page);
        Assert.Contains("<summary style=\"--d:1\">", page);
        Assert.Contains("<div class=\"row\" style=\"--d:2\">", page);
        Assert.Contains("<div class=\"row\" style=\"--d:0\">", page);
    }

    [Fact]
    public void Backslashes_and_dots_and_leading_slashes_in_a_path_are_tidied_into_the_same_tree()
    {
        var page = View(Archive("one\\two.txt", "./one/three.txt", "/one//four.txt"));

        Assert.Equal(["one", "four.txt", "three.txt", "two.txt"], Names(page));
        Assert.Single(Regex.Matches(page, "<details"));
    }

    [Fact]
    public void Two_files_of_the_same_name_are_both_listed()
    {
        var page = View(Archive("a.txt", "a.txt"));

        Assert.Equal(["a.txt", "a.txt"], Names(page));
    }

    [Fact]
    public void A_small_archive_is_shown_unfolded_and_a_big_one_folded_below_the_top()
    {
        var small = View(Archive("a/b/c.txt"));
        Assert.Equal(2, Regex.Matches(small, "<details open>").Count);

        var big = View(Archive(Enumerable.Range(0, 400).Select(i => $"top/inner/file{i}.txt").ToArray()));
        Assert.Single(Regex.Matches(big, "<details open>"));
        Assert.Equal(2, Regex.Matches(big, "<details").Count);
    }

    [Fact]
    public void Sizes_are_written_in_the_units_a_person_reads()
    {
        Assert.Equal("0 B", ZipPage.Size(0));
        Assert.Equal("1023 B", ZipPage.Size(1023));
        Assert.Equal("1 KB", ZipPage.Size(1024));
        Assert.Equal("1.5 KB", ZipPage.Size(1536));
        Assert.Equal("3 MB", ZipPage.Size(3L * 1024 * 1024));
        Assert.Equal("2.5 GB", ZipPage.Size(2560L * 1024 * 1024));
        Assert.Equal("2048 TB", ZipPage.Size(2048L * 1024 * 1024 * 1024 * 1024));
    }

    [Fact]
    public void Sizes_do_not_follow_the_computers_language()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("1.5 KB", ZipPage.Size(1536));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_file_that_compresses_shows_its_packed_size()
    {
        var page = View(CompressedArchive());

        Assert.Contains("97.7 KB", page);
        Assert.Contains("B packed", page);
    }

    static byte[] CompressedArchive()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("zeros.txt", CompressionLevel.Optimal);
            using var writer = entry.Open();
            writer.Write(Encoding.UTF8.GetBytes(new string('0', 100_000)));
        }

        return stream.ToArray();
    }

    // ----- Nothing in the archive can do anything on the page -----

    [Fact]
    public void Names_are_encoded_so_a_name_cannot_put_markup_in_the_page()
    {
        var page = View(Archive("<script>alert(1)<.script>.txt", "\"><img src=x onerror=y>.txt"));

        Assert.DoesNotContain("<script", page);
        Assert.DoesNotContain("<img", page);
        Assert.Contains("&lt;script&gt;alert(1)&lt;.script&gt;.txt", page);
    }

    [Fact]
    public void Nothing_in_the_page_is_a_link_or_loads_anything()
    {
        var page = View(Archive("a/b.txt", "c.html", "http://example.com/x.png"));

        Assert.DoesNotContain("<a ", page);
        Assert.DoesNotContain("href", page);
        Assert.DoesNotContain("<script", page);
        Assert.DoesNotContain("src=", page);
        Assert.DoesNotContain("url(", page);
    }

    [Fact]
    public void A_name_over_the_limit_is_cut()
    {
        var page = View(Archive(new string('n', 1000) + ".txt"));

        var name = Assert.Single(Names(page));
        Assert.Equal(ZipPage.MaxNameLength, name.Length);
        Assert.EndsWith("…", name);
    }

    [Fact]
    public void A_path_deeper_than_the_limit_stops_nesting_and_keeps_the_rest_in_one_name()
    {
        var path = string.Join('/', Enumerable.Range(0, 100).Select(i => $"d{i}")) + "/file.txt";

        var page = View(Archive(path));

        Assert.Equal(ZipPage.MaxDepth - 1, Regex.Matches(page, "<details").Count);
        Assert.Contains("--d:" + (ZipPage.MaxDepth - 1) + "\"", page);
    }

    [Fact]
    public void An_archive_with_more_entries_than_the_limit_lists_the_first_and_says_so()
    {
        var page = View(Archive(Enumerable.Range(0, ZipPage.MaxEntries + 5).Select(i => $"f{i}.txt").ToArray()));

        Assert.Equal(ZipPage.MaxEntries, Names(page).Count);
        Assert.Contains($"The first {ZipPage.MaxEntries:N0} of {ZipPage.MaxEntries + 5:N0} entries only", page);
    }

    [Fact]
    public void A_page_stays_under_what_Jot_accepts_even_for_an_archive_of_long_paths()
    {
        var names = Enumerable.Range(0, ZipPage.MaxEntries)
            .Select(i => string.Join('/', Enumerable.Range(0, 30).Select(j => $"{i}-{j}-{new string('x', 200)}")) + "/f.txt")
            .ToArray();

        var page = View(Archive(names));

        Assert.True(Encoding.UTF8.GetByteCount(page) < 16 * 1024 * 1024);
        Assert.Contains("too big to show in full", page);
        Assert.EndsWith("</html>\n", page);
    }

    // ----- Archives that can't be shown -----

    [Fact]
    public void An_empty_archive_says_so()
    {
        var page = View(Archive(Array.Empty<string>()));

        Assert.Contains("This archive is empty.", page);
        Assert.DoesNotContain("<details", page);
    }

    [Fact]
    public void A_file_that_is_not_a_zip_says_so_and_does_not_throw()
    {
        var page = View(Encoding.UTF8.GetBytes("This is not a zip."), "notes.zip");

        Assert.Contains("look like a zip archive", page);
        Assert.Contains("<title>notes.zip</title>", page);
    }

    [Fact]
    public void A_file_with_nothing_in_it_says_so_and_does_not_throw()
    {
        Assert.Contains("look like a zip archive", View([]));
    }

    [Fact]
    public void An_archive_cut_short_says_so_and_does_not_throw()
    {
        var bytes = Archive(("a.txt", new string('a', 5000)), ("b.txt", new string('b', 5000)));

        Assert.Contains("look like a zip archive", View(bytes[..(bytes.Length / 2)]));
    }
}
