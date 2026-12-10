using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Jot.Services.Export;
using Jot.Plugins;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Implementations;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Notes;
using Jot.Services.Projects;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Models;
using Jot.Services.Search;
using Jot.Services.Settings.Implementations;
using Jot.Services.Text;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

var failed = 0;
var passed = 0;

void Equal(string what, object? expected, object? actual)
{
    if (Equals(expected, actual))
    {
        passed++;
        return;
    }

    failed++;
    Console.WriteLine($"FAILED  {what}\n  expected: {Show(expected)}\n  actual:   {Show(actual)}");
}

static string Show(object? value) => value is null ? "(null)" : value.ToString()!.Replace("\n", "⏎");

static string[] Lines(string text) => text.Split('\n');

static MarkdownTable Read(string text) => MarkdownTable.Find(Lines(text), 0)!.Table;

static string Write(MarkdownTable table) => string.Join('\n', table.Write());

static string Cells(MarkdownTable table) =>
    string.Join(';', Enumerable.Range(0, table.RowCount).Select(r => string.Join(',', Enumerable.Range(0, table.ColumnCount).Select(c => table[r, c]))));

static string Copied(string text) =>
    MarkdownTable.ParseCopiedCells(text) is { } rows ? string.Join(';', rows.Select(r => string.Join(',', r))) : "(text)";

// ----- Finding a table. -----

var note = Lines("# Title\n\nBefore | not a table\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\nAfter");
var found = MarkdownTable.Find(note, 6)!;
Equal("first line", 4, found.FirstLine);
Equal("line count", 4, found.LineCount);
Equal("found from the dashes", 4, MarkdownTable.Find(note, 5)!.FirstLine);
Equal("a bar in a paragraph", null, MarkdownTable.Find(note, 2));
Equal("after the table", null, MarkdownTable.Find(note, 8));
Equal("in fenced code", null, MarkdownTable.Find(Lines("```\n| a |\n|---|\n```"), 1));
Equal("in a quoted fence", null, MarkdownTable.Find(Lines("> ```\n> | a |\n> |---|\n> ```"), 1));
Equal("dashes with no bar are a heading", null, MarkdownTable.Find(Lines("a | b\n---"), 0));
Equal("no dashes", null, MarkdownTable.Find(Lines("| a | b |\n| 1 | 2 |"), 0));
Equal("without outer bars", "a,b;1,2", Cells(Read("a | b\n--|--\n1 | 2")));
Equal("a rule ends it", 2, MarkdownTable.Find(Lines("| a |\n|---|\n---\n| b |"), 0)!.LineCount);
Equal("two tables", 2, MarkdownTable.FindAll(Lines("| a |\n|---|\n\n| b |\n|---|")).Count());
Equal("leaving a quote ends it", 3, MarkdownTable.Find(Lines("> | a |\n> |---|\n> | 1 |\n| 2 |"), 0)!.LineCount);

// ----- Reading the cells. -----

Equal("escaped bar", "x|y,z", Cells(Read("| x\\|y | z |\n|--|--|")).Split(';')[0]);
Equal("escaped bar in code", "`x|y`", Read("| `x\\|y` |\n|--|")[0, 0]);
Equal("other escapes stay", "a\\*b", Read("| a\\*b |\n|--|")[0, 0]);
Equal("escaped backslash then a divider", "a\\\\,b", Cells(Read("| a\\\\| b |\n|--|--|")));
Equal("link with a bar", "[[Note|text]],b", Cells(Read("| [[Note|text]] | b |\n|--|--|")));
Equal("link with an escaped bar", "[[Note|text]]", Read("| [[Note\\|text]] |\n|--|")[0, 0]);
Equal("line breaks", "one\ntwo\nthree", Read("| one<br>two<br />three |\n|--|")[0, 0]);
Equal("a break in code stays", "`<br>`", Read("| `<br>` |\n|--|")[0, 0]);
Equal("short row is filled", "a,b;1,", Cells(Read("| a | b |\n|--|--|\n| 1 |")));
Equal("long row widens the table", "a,;1,2", Cells(Read("| a |\n|--|\n| 1 | 2 |")));
Equal("empty cells", ",;,", Cells(Read("|  |  |\n|--|--|\n|  |  |")));

var aligned = Read("| a | b | c | d |\n| :-- | :-: | --: | --- |");
Equal("alignment", "Left,Center,Right,None", string.Join(',', Enumerable.Range(0, 4).Select(aligned.Alignment)));

// ----- Writing. -----

Equal("lined up", "| Name  | Qty |\n| ----- | --: |\n| Apple | 3   |", Write(Read("|Name|Qty|\n|-|-:|\n|Apple|3|")));
Equal("quote and indent kept", "  > | a   |\n  > | --- |\n  > | 1   |", Write(Read("  > |a|\n  > |-|\n  > |1|")));

var typed = Read("| a |\n|---|\n| 1 |");
typed[1, 0] = "x|y\r\nz";
Equal("bar and new line", "x\\|y<br>z", typed.Write()[2].Trim('|', ' '));
typed[1, 0] = "x\\|y";
Equal("a bar typed escaped isn't escaped twice", "x\\|y", typed.Write()[2].Trim('|', ' '));
typed[1, 0] = "ends\\";
Equal("a cell ending in a backslash", "ends\\", Read(Write(typed))[1, 0]);

var hard = "| Head | [[Note\\|text]] | `a\\|b` |\n| :--- | :------------: | -----: |\n| one<br>two | \\\\\\| | \\* |";
var once = Write(Read(hard));
Equal("reading what was written", Cells(Read(hard)), Cells(Read(once)));
Equal("writing is settled", once, Write(Read(once)));

var wide = Read($"| a | b |\n|--|--|\n| {new string('x', 60)} | y |");
Equal("padding is capped", 40, wide.Write()[0].IndexOf('|', 1) - 3);

// ----- Rows and columns. -----

MarkdownTable Three() => Read("| n | v |\n|--|--:|\n| b | 10 |\n| a | 9 |\n| c |  |");

var t = Three();
t.InsertRow(0);
Equal("a row never goes above the headings", "n,v;,;b,10;a,9;c,", Cells(t));
t.DeleteRow(1);
t.DeleteRow(0);
Equal("the headings aren't deleted", "n,v;b,10;a,9;c,", Cells(t));
Equal("move down", true, t.MoveRow(1, 1));
Equal("moved", "n,v;a,9;b,10;c,", Cells(t));
Equal("not above the headings", false, t.MoveRow(1, -1));
Equal("not past the end", false, t.MoveRow(3, 1));
t.DuplicateRow(1);
Equal("duplicate row", "n,v;a,9;a,9;b,10;c,", Cells(t));

t = Three();
t.InsertColumn(1);
Equal("insert column", "n,,v;b,,10;a,,9;c,,", Cells(t));
Equal("the alignment moves with it", ColumnAlignment.Right, t.Alignment(2));
t.DeleteColumn(1);
Equal("move column", true, t.MoveColumn(1, -1));
Equal("column moved", "v,n;10,b;9,a;,c", Cells(t));
Equal("with its alignment", ColumnAlignment.Right, t.Alignment(0));
t.DuplicateColumn(0);
Equal("duplicate column", "v,v,n;10,10,b;9,9,a;,,c", Cells(t));
t.DeleteColumn(0);
t.DeleteColumn(0);
t.DeleteColumn(0);
Equal("one column is always left", 1, t.ColumnCount);

t = Three();
t.Sort(1, false);
Equal("numbers", "n,v;a,9;b,10;c,", Cells(t));
t.Sort(1, true);
Equal("numbers backwards, empty last", "n,v;b,10;a,9;c,", Cells(t));
t.Sort(0, false);
Equal("text", "n,v;a,9;b,10;c,", Cells(t));

var copy = t.Clone();
copy[1, 0] = "changed";
Equal("a clone is its own", "a", t[1, 0]);

// ----- Pasting. -----

Equal("plain text", "(text)", Copied("hello"));
Equal("typed lines", "(text)", Copied("one\ntwo"));
Equal("a block", "a,b;c,d", Copied("a\tb\r\nc\td\r\n"));
Equal("a column", "a;b", Copied("a\r\nb\r\n"));
Equal("one cell", "a", Copied("a\r\n"));
Equal("a cell with a new line", "one\ntwo,b", Copied("\"one\ntwo\"\tb\r\n"));
Equal("quotes in a quoted cell", "say \"hi\"\n,b", Copied("\"say \"\"hi\"\"\n\"\tb"));
Equal("a quote that is only part of the cell", "\"a\" b,c", Copied("\"a\" b\tc"));
Equal("empty cells", ",x,;,,", Copied("\tx\t\r\n\t\t\r\n"));

t = Read("| a | b |\n|--|--|\n| 1 | 2 |");
t.Paste(1, 1, MarkdownTable.ParseCopiedCells("x\ty\nz\tw\n")!);
Equal("paste grows the table", "a,b,;1,x,y;,z,w", Cells(t));

// ----- Links and pictures. -----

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

// ----- Cleaning up pictures that are no longer used. -----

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

// ----- Exporting: Markdown to a page. -----

static string Page(string markdown) => NoteHtml.Body(markdown, "", "").Trim();

Equal("highlight", "<p><mark>this</mark></p>", Page("==this=="));
Equal("a break", "<p>a<br />\nb</p>", Page("a<br>b"));
Equal("a break in code is as typed", "<p><code>&lt;br&gt;</code></p>", Page("`<br>`"));
Equal("other HTML is as typed", "<p>&lt;script&gt;x&lt;/script&gt;</p>", Page("<script>x</script>"));
Equal("a web link stays", "<p><a href=\"https://example.com\">w</a></p>", Page("[w](https://example.com)"));
Equal("a script link doesn't", "<p>w</p>", Page("[w](javascript:alert%281%29)"));
Equal("nor one to another note", "<p><em>w</em></p>", Page("[*w*](other.md)"));
Equal("a bar in a cell", true, Page("| a |\n|---|\n| x \\| y |").Contains("<td>x | y</td>"));

var pictures = Directory.CreateTempSubdirectory("jot-tests-").FullName;
try
{
    var inside = Path.Combine(pictures, "project");
    Directory.CreateDirectory(Path.Combine(inside, "My Note.assets"));
    File.WriteAllBytes(Path.Combine(inside, "My Note.assets", "a.png"), [1, 2, 3]);
    File.WriteAllBytes(Path.Combine(pictures, "outside.png"), [1, 2, 3]);

    Equal("a picture goes into the page", "<p><img src=\"data:image/png;base64,AQID\" alt=\"a\" /></p>", NoteHtml.Body("![a](My%20Note.assets/a.png)", inside, inside).Trim());
    Equal("not one outside the project", "<p>o</p>", NoteHtml.Body("![o](../outside.png)", inside, inside).Trim());
}
finally
{
    Directory.Delete(pictures, recursive: true);
}

// ----- Exporting part of a table. -----

var quoted = Read("> | a | b | c |\n> |:--|--:|---|\n> | 1 | 2 | 3 |\n> | 4 | x \\| y | 6 |\n> | 7 | 8 | 9 |");
Equal("a block of cells keeps its headings", "a,b;1,2;4,x | y", Cells(quoted.Part([1, 2], [0, 1])));
Equal("columns apart, in the table's order", "a,c;1,3;4,6;7,9", Cells(quoted.Part([3, 0, 2, 1], [2, 0])));
Equal("rows apart", "a,b,c;1,2,3;7,8,9", Cells(quoted.Part([3, 1], [0, 1, 2])));
Equal("the headings alone", "b", Cells(quoted.Part([0], [1])));
Equal("alignment goes with its column", ColumnAlignment.Right, quoted.Part([1], [1]).Alignment(0));
Equal("out of any quote", "| a   |\n| :-- |\n| 1   |", Write(quoted.Part([1], [0])));
Equal("one column makes a table", true, Page(Write(quoted.Part([2], [1]))).Contains("<td style=\"text-align: right;\">x | y</td>"));
Equal("and so does an empty cell on its own", true, Page(Write(Read("| a | b |\n|---|---|\n| 1 |  |").Part([1], [1]))).Contains("<td></td>"));
Equal("the table it came from is left", 4, quoted.RowCount);

// ----- Exporting: HTML on the Windows clipboard. -----

var clip = ClipboardHtml.ForWindows(NoteHtml.Page("<p>café – naïve</p>", "été"));
var header = System.Text.Encoding.ASCII.GetString(clip, 0, 105);
int Offset(string name) => int.Parse(header.AsSpan(header.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1, 10));
string Between(string from, string to) => System.Text.Encoding.UTF8.GetString(clip, Offset(from), Offset(to) - Offset(from));

Equal("the part pasted, counted in bytes", "<p>café – naïve</p>", Between("StartFragment", "EndFragment").Trim());
Equal("the page starts after the header", true, Between("StartHTML", "EndHTML").StartsWith("<!DOCTYPE html>"));
Equal("and runs to the end", clip.Length, Offset("EndHTML"));

// ----- Exporting the selection of the formatted view. -----

static string Part(string markdown, string before, string selected) => HtmlSelection.Keep(NoteHtml.Body(markdown, "", ""), before, selected).Replace("\n", "");

const string long_ = "# Title\n\nOne **two** three.\n\n- first\n- second\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\nEnd.";
Equal("words, with their style", "<p><strong>wo</strong> thr</p>", Part(long_, "Title\nOne t", "wo thr"));
Equal("the one that was selected of two the same", "<p>b <em>x</em></p>", Part("a *x*\n\nb *x*", "a x\n", "b x"));
Equal("a list item", "<ul><li>second</li></ul>", Part(long_, "Title\nOne two three.\nfirst\n", "second"));
Equal("a numbered list carries on", "<ol start=\"2\"><li>b</li></ol>", Part("1. a\n2. b", "a\n", "b"));
Equal("a table row brings the headings", "<table><thead><tr><th>a</th><th>b</th></tr></thead><tbody><tr><td>3</td><td>4</td></tr></tbody></table>",
    Part(long_, "Title\nOne two three.\nfirst\nsecond\na\nb\n1\n2\n", "3"));
Equal("an empty cell stays a cell", true, Part("| a | b |\n|---|---|\n| 1 |  |", "a\nb\n", "1").Contains("<td></td>"));
Equal("all of it", NoteHtml.Body(long_, "", "").Replace("\n", "").Trim(), Part(long_, "", "Title One two three. first second a b 1 2 3 4 End."));
Equal("nothing", "", Part(long_, "", " "));

// ----- Exporting the selection of the editor. -----

static string Chosen(string text, string from, string to)
{
    var start = text.IndexOf(from, StringComparison.Ordinal);
    return MarkdownSelection.Of(text, start, text.IndexOf(to, start, StringComparison.Ordinal) + to.Length - start);
}

const string source = "## Head\n\nsome words here\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n\n```\ncode one\ncode two\n```";
Equal("words in a line", "words", Chosen(source, "words", "words"));
Equal("a heading keeps its marks", "## Head", Chosen(source, "Head", "Head"));
Equal("whole lines", "## Head\n\nsome words here", Chosen(source, "ead", "some"));
Equal("a table row brings the headings", "| a | b |\n|---|---|\n| 3 | 4 |", Chosen(source, "3", "4"));
Equal("headings alone are still a table", "| a | b |\n|---|---|", Chosen(source, "| a", "b |"));
Equal("code stays code", "```\ncode two\n```", Chosen(source, "code two", "two"));
Equal("windows line ends", "| a |\n|---|\n| 2 |", Chosen("| a |\r\n|---|\r\n| 1 |\r\n| 2 |", "2", "2"));

// ----- Pasting cells into a note. -----

static string Pasted(string text, bool fromSpreadsheet) =>
    CopiedCells.Read(text, fromSpreadsheet) is { } rows ? string.Join(';', rows.Select(r => string.Join(',', r))) : "(text)";

Equal("a spreadsheet's block", "Name,Qty;Nut,2", Pasted("Name\tQty\r\nNut\t2\r\n", true));
Equal("a spreadsheet's one column", "Name;Nut", Pasted("Name\r\nNut\r\n", true));
Equal("a spreadsheet's one cell", "Nut", Pasted("Nut\r\n", true));
Equal("empty ends left off", "a,b;,c", Pasted("a\tb\t\r\n\tc\t\r\n\t\t\r\n", true));
Equal("an even block from elsewhere", "a,b;c,d", Pasted("a\tb\nc\td", false));
Equal("one line from elsewhere", "(text)", Pasted("a\tb\n", false));
Equal("uneven lines from elsewhere", "(text)", Pasted("a\tb\nc\td\te\n", false));
Equal("indented code", "(text)", Pasted("\tif (x)\n\treturn;\n", false));
Equal("prose", "(text)", Pasted("one\ntwo\n", false));
Equal("Excel's formats", true, CopiedCells.IsSpreadsheetFormat("XML Spreadsheet"));
Equal("other formats", false, CopiedCells.IsSpreadsheetFormat("HTML Format"));

var made = MarkdownTable.FromCells(CopiedCells.Read("Item\tCost\tNote\r\nNut\t$1,200.50\t\"two\nlines\"\r\nBolt\t\ta|b\r\n", true)!);
Equal("the table written", "| Item | Cost      | Note         |;| ---- | --------: | ------------ |;| Nut  | $1,200.50 | two<br>lines |;| Bolt |           | a\\|b         |",
    string.Join(';', made.Write()));

// ----- Pasting formatted text into a note. -----

static string Markdown(string html) => HtmlMarkdown.Convert(html) ?? "(text)";

Equal("headings and emphasis", "## A title\n\nSome **bold** and *slanted* words.",
    Markdown("<h2><b>A title</b></h2>\n<p>Some <b>bold </b>and <em>slanted</em> words.</p>"));
Equal("bold from styling", "**yes** no", Markdown("<b style=\"font-weight:normal\"><p><span style=\"font-weight:700\">yes</span> no</p></b>"));
Equal("runs that touch are one", "**ab**", Markdown("<p><b>a</b><b>b</b></p>"));
Equal("lists in lists", "- one\n  - inner\n- two", Markdown("<ul><li>one<ul><li>inner</li></ul></li><li><p>two</p></li></ul>"));
Equal("a numbered list from where it was", "3. c\n4. d", Markdown("<ol start=\"3\"><li>c</li><li>d</li></ol>"));
Equal("Word's lists", "- one\n   1. two",
    Markdown("<p style='mso-list:l0 level1 lfo1'><![if !supportLists]><span style='mso-list:Ignore'>·&nbsp;</span><![endif]>one</p>"
             + "<p style='mso-list:l0 level2 lfo1'><span style='mso-list:Ignore'>1.&nbsp;</span>two</p>"));
Equal("a table", "| Material   | Cost   |\n| ---------- | ------ |\n| one<br>two | a \\| b |",
    Markdown("<table><thead><tr><th><p>Material</p></th><th><b>Cost</b></th></tr></thead><tbody><tr><td><div>one</div><div>two</div></td><td>a | b</td></tr></tbody></table>"));
Equal("a merged cell leaves empty ones", "a,b;wide,;tall,1;,2",
    Cells(Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td colspan=2>wide</td></tr><tr><td rowspan=2>tall</td><td>1</td></tr><tr><td>2</td></tr></table>"))));
Equal("a column all centered", ColumnAlignment.Center,
    Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td>1</td><td align=center>x</td></tr></table>")).Alignment(1));
Equal("one centered cell is not the column", ColumnAlignment.None,
    Read(Markdown("<table><tr><th>a</th><th>b</th></tr><tr><td>c</td><td align=center>x</td></tr><tr><td>d</td><td>y</td></tr></table>")).Alignment(1));
Equal("a table for layout", "**a**\n\nb", Markdown("<table><tr><td><b>a</b></td></tr><tr><td><table><tr><td>b</td></tr></table></td></tr></table>"));
Equal("links", "[the words](https://example.com/a_%28b%29) https://example.com/_x_ here",
    Markdown("<p><a href=\"https://example.com/a_(b)\">the words</a> <a href=\"https://example.com/_x_\">https://example.com/_x_</a> <a href=\"#top\">here</a></p>"));
Equal("code", "```csharp\nif (a < b)\n    c *= 2;\n```", Markdown("<pre><code class=\"language-csharp\">if (a &lt; b)\n    c *= 2;\n</code></pre>"));
Equal("a break in a paragraph", "**a**<br>b", Markdown("<p><br><b>a</b><br>b<br></p>"));
Equal("marks in the words are escaped", "**x** 5 \\* 3 [1] snake_case", Markdown("<p><b>x</b> 5 * 3 [1] snake_case</p>"));
Equal("a paragraph starting with a hash", "\u200B# of **days**", Markdown("<p># of <b>days</b></p>"));
Equal("what isn't shown is left out", "**a**", Markdown("<style>p{}</style><p><b>a</b><span style=\"display: none\">b</span><script>c</script></p>"));
Equal("nothing to keep", "(text)", Markdown("<p>just</p><p><span style=\"color:red\">words</span></p>"));
Equal("code from an editor", "(text)", Markdown("<div style=\"white-space: pre;\"><div><span style=\"font-weight: bold\">var</span> x;</div></div>"));
Equal("the clipboard's header", "<p>café</p>",
    HtmlMarkdown.FromClipboard(ClipboardHtml.ForWindows(NoteHtml.Page("<p>café</p>", "été"))).Trim());
Equal("a line is not a block", false, HtmlMarkdown.IsBlock("**a** word"));
Equal("a list item is", true, HtmlMarkdown.IsBlock("- a"));

// ----- Deleting. -----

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

// ----- Renaming folders. -----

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

// ----- Links when files and folders move. -----
{
    var linked = Path.Combine(Path.GetTempPath(), "jot-tests-" + Guid.NewGuid().ToString("N"));
    var content = new ProjectContentService();
    string Full(string relative) => Path.Combine(linked, relative);
    void Put(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllText(Full(relative), text);
    }

    string Get(string relative) => File.ReadAllText(Full(relative));

    try
    {
        Put("kitchen/cabinets.md", "# Cabinet layout\n\n[plan](plan.pdf) ![](cabinets.assets/a.png) [out](../index.md)\n[[Cabinet layout]] [[Index]]\n");
        Put("kitchen/plan.pdf", "pdf");
        Put("kitchen/cabinets.assets/a.png", "png");
        Put("kitchen/folder.json", "{\"Name\":\"Kitchen\"}");
        Put("index.md", "# Index\n\n[c](kitchen/cabinets.md#top) [[Kitchen/Cabinet layout|here]] [[kitchen/cabinets]] [[Cabinet layout]]\n"
            + "[web](https://example.com/kitchen/x) `[c](kitchen/cabinets.md)` [gone](kitchen/nothing.md)\n\n```\n[[kitchen/cabinets]]\n```\n[ref]: kitchen/plan.pdf\n");

        var result = content.RenameFolder(linked, "kitchen", "The Galley");
        Equal("renaming a folder says the links were changed", "Updated the links in 1 note.", result.Reason);
        Equal("links into a renamed folder follow it", "# Index\n\n[c](the-galley/cabinets.md#top) [[The Galley/Cabinet layout|here]] [[the-galley/cabinets]] [[Cabinet layout]]\n"
            + "[web](https://example.com/kitchen/x) `[c](kitchen/cabinets.md)` [gone](kitchen/nothing.md)\n\n```\n[[kitchen/cabinets]]\n```\n[ref]: the-galley/plan.pdf\n", Get("index.md"));
        Equal("links within it are left alone", true, Get("the-galley/cabinets.md").Contains("[plan](plan.pdf) ![](cabinets.assets/a.png) [out](../index.md)"));

        Directory.CreateDirectory(Full("house/ground floor"));
        result = content.Move(linked, "the-galley", Path.Combine("house", "ground floor"));
        Equal("moving a folder updates links both ways", "Updated the links in 2 notes.", result.Reason);
        Equal("into it, with spaces escaped", true, Get("index.md").Contains("[c](house/ground%20floor/the-galley/cabinets.md#top)"));
        Equal("out of it", true, Get("house/ground floor/the-galley/cabinets.md").Contains("[out](../../../index.md)"));

        result = content.Move(linked, Path.Combine("house", "ground floor", "the-galley", "cabinets.md"), "");
        var cabinets = Get("cabinets.md");
        Equal("a moved note's links to what stayed", true, cabinets.Contains("[plan](house/ground%20floor/the-galley/plan.pdf)") && cabinets.Contains("[out](index.md)"));
        Equal("its pictures go with it, so those links stand", true, cabinets.Contains("![](cabinets.assets/a.png)"));
        Equal("a wiki link loses folders that are wrong", true, Get("index.md").Contains("[[Cabinet layout|here]] [[cabinets]]"));

        Put("notes/todo.md", "# Todo\n");
        Put("shed/todo.md", "# Todo\n");
        Put("shed/list.md", "# List\n\n[[Todo]]\n");
        content.Move(linked, Path.Combine("shed", "list.md"), "notes");
        Equal("a wiki link keeps its note when another of the name is now nearer", "# List\n\n[[shed/Todo]]\n", Get("notes/list.md").Replace("\r\n", "\n"));

        Equal("a move that breaks nothing says nothing", null, content.Move(linked, Path.Combine("notes", "todo.md"), "house").Reason);
    }
    finally
    {
        Directory.Delete(linked, recursive: true);
    }
}

// ----- Renaming a file. -----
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

// ----- Adding files from outside, and what kind a file is. -----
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

// ----- Text formats: laying JSON out for reading. -----
{
    var formats = new Jot.Plugins.CommonTextFormats.CommonTextFormatsPlugin();
    Equal("the plugin lists json", true, formats.Extensions.Contains(".json") && formats.Extensions.Contains(".csv"));
    Equal("and none that Jot shows itself", false, formats.Extensions.Any(x => x is ".md" or ".txt" or ".png" or ".pdf"));
    Equal("json is laid out", "{\r\n  \"kitchen\": 11550,\r\n  \"rooms\": [\r\n    \"hall\",\r\n    \"café\"\r\n  ]\r\n}".Replace("\r\n", "\n"),
        formats.FormatForReading(".json", "{\"kitchen\":11550,\"rooms\":[\"hall\",\"café\"]}")?.Replace("\r\n", "\n"));
    Equal("numbers keep their digits", true, formats.FormatForReading(".json", "[1.50,1e3,12345678901234567890]")!.Contains("1.50") && formats.FormatForReading(".json", "[1.50,1e3,12345678901234567890]")!.Contains("12345678901234567890"));
    Equal("angle brackets and quotes aren't escaped", true, formats.FormatForReading(".json", "{\"a\":\"<b>\"}")!.Contains("\"<b>\""));
    Equal("already laid out is left as it is", null, formats.FormatForReading(".json", formats.FormatForReading(".json", "[1]")!));
    Equal("not json is left as it is", null, formats.FormatForReading(".json", "{ nope"));
    Equal("comments aren't dropped", null, formats.FormatForReading(".json", "{ /* note */ \"a\": 1 }"));
    Equal("other formats are left as they are", null, formats.FormatForReading(".csv", "a,b\n1,2"));
    Equal("an empty file", null, formats.FormatForReading(".json", ""));

    // XML and YAML are laid out too.
    string Layout(string? text) => text is null ? "(none)" : text.Replace("\r\n", "\n");
    Equal("xml gets one element to a line", "<a x=\"1\">\n  <b>t</b>\n  <c />\n</a>", Layout(formats.FormatForReading(".xml", "<a x=\"1\"><b>t</b><c/></a>")));
    Equal("xml keeps its declaration, comments, cdata and entities",
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- note -->\n<a>\n  <b><![CDATA[1 < 2 & 3]]></b>\n  <c>x &amp; y &lt; z</c>\n</a>",
        Layout(formats.FormatForReading(".xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><!-- note --><a><b><![CDATA[1 < 2 & 3]]></b><c>x &amp; y &lt; z</c></a>")));
    Equal("xml text between tags isn't pushed onto new lines", "(none)", Layout(formats.FormatForReading(".xml", "<p>Hello <b>big</b> world</p>")));
    Equal("xml already laid out is left as it is", "(none)", Layout(formats.FormatForReading(".xml", formats.FormatForReading(".xml", "<a><b/></a>")!)));
    Equal("xml that isn't xml is left as it is", "(none)", Layout(formats.FormatForReading(".xml", "<a><b></a>")));
    Equal("a document type is left as it is, and nothing is fetched", "(none)", Layout(formats.FormatForReading(".xml", "<!DOCTYPE a SYSTEM \"http://127.0.0.1:1/x.dtd\"><a><b/></a>")));
    Equal("yaml in flow style becomes block style", "a: 1\nb:\n  - 1\n  - 2\n  - c: d\n\"e f\": \"g\"", Layout(formats.FormatForReading(".yaml", "{a: 1, b: [1, 2, {c: d}], \"e f\": \"g\"}")).TrimEnd());
    Equal("yaml keeps comments, anchors and multi-line text",
        "# top\nbase: &b\n  x: 1 # one\nuse:\n  <<: *b\n  text: |\n    line one\n    line two",
        Layout(formats.FormatForReading(".yml", "# top\nbase: &b {x: 1} # one\nuse:\n  <<: *b\n  text: |\n    line one\n    line two\n")).TrimEnd());
    Equal("yaml with uneven indentation is made even", "a:\n  b:\n    - 1\n    - 2", Layout(formats.FormatForReading(".yaml", "a:\n     b:\n      - 1\n      - 2\n")).TrimEnd());
    Equal("yaml already laid out is left as it is", "(none)", Layout(formats.FormatForReading(".yaml", "a:\n  b:\n    - 1\n    - 2\n")));
    Equal("yaml that isn't yaml is left as it is", "(none)", Layout(formats.FormatForReading(".yaml", "a: [1\n")));
    Equal("two yaml documents", true, Layout(formats.FormatForReading(".yaml", "a: {b: 1}\n---\nc: [2]\n")).Contains("---"));
    Equal("an empty yaml file", "(none)", Layout(formats.FormatForReading(".yaml", "")));
}

// ----- Text formats: CSV and TSV as tables. -----
{
    var formats = new Jot.Plugins.CommonTextFormats.CommonTextFormatsPlugin();
    string Join(IReadOnlyList<IReadOnlyList<string>>? rows) => rows is null ? "(none)" : string.Join(" / ", rows.Select(r => string.Join("|", r)));
    Equal("csv and tsv are tables", ".csv,.tsv", string.Join(",", formats.TableExtensions));
    Equal("a plain file", "item|cost / cabinets|8400", Join(formats.ReadTable(".csv", "item,cost\ncabinets,8400\n")));
    Equal("windows line endings and no final break", "a|b / 1|2", Join(formats.ReadTable(".csv", "a,b\r\n1,2")));
    Equal("quotes, commas and doubled quotes", "name|note / Smith, J|says \"hi\"", Join(formats.ReadTable(".csv", "name,note\n\"Smith, J\",\"says \"\"hi\"\"\"\n")));
    Equal("a line break inside quotes", "a|b / x\ny|z", Join(formats.ReadTable(".csv", "a,b\n\"x\ny\",z\n")));
    Equal("empty cells and short rows", "a|b|c / 1||3 / 4", Join(formats.ReadTable(".csv", "a,b,c\n1,,3\n4\n")));
    Equal("semicolons when the first line uses them", "a|b / 1,5|2", Join(formats.ReadTable(".csv", "a;b\n1,5;2\n")));
    Equal("tabs in a tsv", "a|b / 1|2", Join(formats.ReadTable(".tsv", "a\tb\n1\t2\n")));
    Equal("an empty file has no rows", "", Join(formats.ReadTable(".csv", "")));
    Equal("a blank line is a row of one empty cell", "a /  / b", Join(formats.ReadTable(".csv", "a\n\nb\n")));
    Equal("a different extension isn't read", "(none)", Join(formats.ReadTable(".json", "{}")));

    // Writing keeps the file's separator and line endings, and quotes only what needs it.
    string[][] cells = [["name", "note"], ["Smith, J", "says \"hi\""], ["x", " pad"], ["", "line\nbreak"]];
    Equal("written with commas and quotes", "name,note\r\n\"Smith, J\",\"says \"\"hi\"\"\"\r\nx,\" pad\"\r\n,\"line\nbreak\"\r\n", formats.WriteTable(".csv", cells, "a,b\r\n1,2\r\n"));
    Equal("no final break when the file had none", "a,b\n1,2", formats.WriteTable(".csv", [["a", "b"], ["1", "2"]], "x,y\n3,4"));
    Equal("semicolons stay semicolons", "a;b\n1,5;2\n", formats.WriteTable(".csv", [["a", "b"], ["1,5", "2"]], "x;y\n"));
    Equal("a tsv stays tabs", "a\tb\n", formats.WriteTable(".tsv", [["a", "b"]], "x\ty\n"));
    // Reading what was written gives the cells back.
    Equal("round trip", Join(cells), Join(formats.ReadTable(".csv", formats.WriteTable(".csv", cells, "a,b\n")!)));
    Equal("a file that is already as written comes back the same", "a,b\n1,\"x,y\"\n", formats.WriteTable(".csv", formats.ReadTable(".csv", "a,b\n1,\"x,y\"\n")!, "a,b\n1,\"x,y\"\n"));
}

// ----- Showing a web page: the plugin that cleans it. -----
{
    var site = Path.Combine(Path.GetTempPath(), "jot-tests-" + Guid.NewGuid().ToString("N"));
    var outside = Path.Combine(Path.GetTempPath(), "jot-tests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(site, "pages", "img"));
    Directory.CreateDirectory(outside);
    try
    {
        File.WriteAllBytes(Path.Combine(site, "pages", "img", "logo.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(outside, "secret.png"), [9, 9, 9]);
        File.WriteAllText(Path.Combine(site, "pages", "style.css"), "@import url(https://evil.example/x.css); p { color: red; background: url(img/logo.png); } i { background: url(https://evil.example/t.png) }");
        var plugin = new Jot.Plugins.Html.HtmlFilePlugin();
        string View(string html, string name = "page.html") =>
            plugin.ViewAsync(new Jot.Plugins.ViewFileArgs(".html", name, System.Text.Encoding.UTF8.GetBytes(html), "Site", site, "pages"), default).AsTask().Result;

        // The page without its source section, which holds the file as it was: what was cleaned out of the page is still there to read.
        string Shown(string whole) => System.Text.RegularExpressions.Regex.Replace(whole, "<div id=\"jot-source\">.*?</div>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        var whole = View("<!DOCTYPE html><html><head><title>T</title><meta http-equiv=\"refresh\" content=\"0; url=https://evil.example\">"
            + "<base href=\"https://evil.example/\"><link rel=\"stylesheet\" href=\"style.css\"><link rel=\"stylesheet\" href=\"https://evil.example/s.css\"><script src=\"https://evil.example/a.js\"></script>"
            + "<style>@import 'https://evil.example/y.css'; h1 { color: blue }</style></head>"
            + "<body onload=\"x()\"><h1 onclick=\"x()\">Hello</h1><script>alert(1)</script><iframe src=\"https://evil.example\"></iframe>"
            + "<img src=\"img/logo.png\" alt=\"logo\"><img src=\"https://evil.example/pixel.gif\"><img src=\"../../outside/secret.png\"><img src=\"data:image/png;base64,AQID\">"
            + "<a href=\"other.html#top\">other</a> <a href=\"https://example.com/a?b=1&amp;c=2\">web</a> <a href=\"javascript:alert(1)\">js</a> <a href=\"../../outside/x.html\">out</a> <a href=\"#here\">here</a>"
            + "<form action=\"https://evil.example/send\"><input name=\"q\"><button formaction=\"https://evil.example\">go</button></form></body></html>");
        var page = Shown(whole);
        Equal("the doctype is kept", true, page.StartsWith("<!DOCTYPE html>"));
        Equal("scripts are gone", false, page.Contains("<script", StringComparison.OrdinalIgnoreCase) || page.Contains("alert(1)"));
        Equal("and events", false, page.Contains("onclick") || page.Contains("onload"));
        Equal("and frames, bases and refreshes", false, page.Contains("<iframe") || page.Contains("<base") || page.Contains("refresh"));
        Equal("a form sends nowhere", false, page.Contains("evil.example/send") || page.Contains("formaction"));
        Equal("nothing is loaded from the web", false, page.Contains("pixel.gif") || page.Contains("s.css") || page.Contains("y.css") || page.Contains("t.png") || page.Contains("a.js"));
        Equal("a policy says so", true, page.Contains("Content-Security-Policy") && page.Contains("default-src 'none'"));
        Equal("a project picture is put in", true, page.Contains("src=\"data:image/png;base64,AQID\"") && page.Contains("data:image/png;base64,AQID"));
        Equal("a picture of the page's own folder", true, page.Contains("base64,AQID"));
        Equal("a picture outside the project is not", false, page.Contains("base64,CQkJ"));
        Equal("a style sheet is put in, with its picture", true, page.Contains("color: red") && page.Contains("url(data:image/png;base64,AQID)"));
        Equal("a web import is taken out", false, page.Contains("@import"));
        Equal("a link to a file of the project", true, page.Contains("href=\"" + new Uri(Path.Combine(site, "pages", "other.html")).AbsoluteUri + "#top\""));
        Equal("a web link stays", true, page.Contains("href=\"https://example.com/a?b=1&amp;c=2\""));
        Equal("a script link goes", false, page.Contains("javascript:"));
        Equal("and one out of the project", false, page.Contains("outside/x.html") || page.Contains("x.html"));
        Equal("a place in the page stays", true, page.Contains("href=\"#here\""));
        Equal("the bar says what was left out", true, page.Contains("id=\"jot-bar\"") && page.Contains("2 scripts removed") && page.Contains("from the web not loaded"));
        Equal("the source is a click away", true, whole.Contains("id=\"jot-source\"") && whole.Contains("&lt;h1 onclick=") && page.Contains("href=\"#jot-source\""));
        Equal("and the inline style kept what was safe", true, page.Contains("h1 { color: blue }"));

        var fragment = View("<p>Just <b>words</b></p>");
        Equal("a fragment becomes a page", true, fragment.Contains("<html>") && fragment.Contains("<head>") && fragment.Contains("<body>") && fragment.Contains("<b>words</b>"));
        Equal("a clean page says nothing was left out", true, fragment.Contains("Scripts and anything from the web are not loaded."));
        Equal("no doctype is added", false, fragment.Contains("<!DOCTYPE"));
        Equal("an empty file", true, View("").Contains("id=\"jot-bar\""));
        Equal("a style cannot end its tag early", false, Shown(View("<style>p { content: '</style><script>x</script>' }</style>")).Contains("<script>"));
        Equal("svg keeps its shapes but not its script", true, Shown(View("<svg onload=\"x()\"><script>x()</script><circle r=\"4\"/></svg>")) is var svg && svg.Contains("<circle") && !svg.Contains("onload") && !svg.Contains("<script"));
        Equal("a name in the bar is escaped", true, Shown(View("<p>x</p>", "a<b>.html")).Contains("a&lt;b&gt;.html"));
    }
    finally
    {
        Directory.Delete(site, recursive: true);
        Directory.Delete(outside, recursive: true);
    }
}

// ----- Noticing changes made by other programs. -----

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

// ----- Bringing a list up to date without starting it again. -----

var events = 0;
var created = 0;

string Merged(ObservableCollection<StringWriter> items, string wanted, string? still = null)
{
    ListMerge.Apply(items, wanted.Split(',', StringSplitOptions.RemoveEmptyEntries),
        x => x.ToString(), x => x, x => { created++; var made = new StringWriter(); made.Write(x); return made; }, (_, _) => { },
        x => x.ToString() == still);
    return string.Join(',', items);
}

var list = new ObservableCollection<StringWriter>();
Merged(list, "a,b,c,d");
var original = list.ToList();
var moved = new List<string>();
list.CollectionChanged += (_, e) =>
{
    events++;
    if (e.OldItems is not null)
        moved.AddRange(e.OldItems.Cast<object>().Select(x => x.ToString()!));
};

created = 0;
Equal("the same again", "a,b,c,d", Merged(list, "a,b,c,d"));
Equal("changes nothing at all", 0, events + created);
Equal("added and removed", "a,new,c,d", Merged(list, "a,new,c,d"));
Equal("only the new one is made", 1, created);
Equal("what stayed is the same item", true, ReferenceEquals(list[0], original[0]) && ReferenceEquals(list[2], original[2]));

foreach (var order in new[] { "d,c,new,a", "a,c,d,new", "c,a,new,d", "new,d,a,c" })
{
    moved.Clear();
    Equal($"reordered to {order}", order, Merged(list, order, still: "c"));
    Equal("without moving the one that is to stay", false, moved.Contains("c"));
}

Equal("emptied", "", Merged(list, ""));

// ----- Going to a match in an opened file. -----
{
    string[] lines = ["# Oak order", "", "intro", "one oak board", "oak and elm boards"];
    string Spot(string title, params string[] terms) => ProjectSearch.Spot(lines, title, terms) is { } x ? $"{x.Piece},{x.Start},{x.Length}" : "none";
    Equal("the line with most of the words", "4,0,3", Spot("Oak order", "elm", "oak"));
    Equal("the first of equals, past the title's own heading", "3,4,3", Spot("Oak order", "oak"));
    Equal("a heading that isn't the title counts", "0,2,3", Spot("Something else", "oak"));
    Equal("words only in the title lead nowhere", "none", Spot("Oak order", "order"));
}

// ----- Searching every project. -----

Equal("words", "kitchen|plan", string.Join('|', ProjectSearch.Terms("  kitchen   plan ")));
Equal("a phrase stays together", "the plan|tiles", string.Join('|', ProjectSearch.Terms("\"the plan\" tiles")));
Equal("a quote not yet closed", "a|b c", string.Join('|', ProjectSearch.Terms("a \"b c")));
Equal("the same word twice", "Tile", string.Join('|', ProjectSearch.Terms("Tile tile")));
Equal("nothing but quotes", 0, ProjectSearch.Terms(" \"\" ").Count);

var searched = Path.Combine(Path.GetTempPath(), "jot-search-" + Guid.NewGuid().ToString("N"));
try
{
    var age = 0;
    string Put(string path, string text)
    {
        var full = Path.Combine(searched, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        // Each written later than the one before, so "latest first" has an order to be.
        File.SetLastWriteTimeUtc(full, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(age++));
        return full;
    }

    Put("home/plan.md", "# Kitchen plan\n\nOrder the oak worktop.\n");
    Put("home/quotes/folder.json", "{ \"Name\": \"Quotes in\" }");
    Put("home/quotes/joinery.md", "# Joinery\n\n- The **oak** costs more than the kitchen budget.\n");
    Put("home/list.txt", "screws\noak dowels\n");
    Put("home/oak.png", "not text");
    Put("home/page.html", "<p>oak</p>");
    Put("home/.trash/old.md", "oak");
    Put("home/plugins/Thing/oak.txt", "oak");
    Put("home/plan.assets/oak.txt", "oak");
    Put("home/project.json", "{ \"Name\": \"oak\" }");
    Put("garden/beds.md", "# Raised beds\n\nOak sleepers.\n");

    var projects = new[]
    {
        new ProjectInfo("Home Renovation", "home", Path.Combine(searched, "home"), DateTime.Now, true),
        new ProjectInfo("Oak Garden", "garden", Path.Combine(searched, "garden"), DateTime.Now, true),
    };
    var search = new ProjectSearch(new ProjectContentService(useRecycleBin: false));
    var hits = new List<SearchHit>();

    SearchSummary Find(string query)
    {
        hits.Clear();
        return search.Run(projects, query, hits.Add);
    }

    static string Shown(IReadOnlyList<MatchRun> runs) => string.Concat(runs.Select(x => x.IsMatch ? $"[{x.Text}]" : x.Text));

    string Names() => string.Join(", ", hits.Select(x => x.RelativePath?.Replace('\\', '/') ?? x.Project.Name));

    Find("oak");
    Equal("projects, then names, then text latest first, without hidden things or web pages' text",
        "Oak Garden, oak.png, beds.md, list.txt, quotes/joinery.md, plan.md", Names());
    Equal("a project's own page of results has no file", true, hits[0].RelativePath is null);
    Equal("the line that matched", "The **[oak]** costs more than the kitchen budget.", Shown(hits.Single(x => x.RelativePath?.EndsWith("joinery.md") == true).Snippet));
    Equal("the folder's title", "Quotes in", string.Join('/', hits.Single(x => x.RelativePath?.EndsWith("joinery.md") == true).Folder));

    Find("KITCHEN oak");
    Equal("every word, wherever it is", "quotes/joinery.md, plan.md", Names());
    Equal("a title is marked", "[Kitchen] plan", Shown(hits[1].Title));
    Equal("with a line for the other word", "Order the [oak] worktop.", Shown(hits[1].Snippet));
    Find("joinery oak");
    Equal("words split between title and text", "quotes/joinery.md", Names());
    Find("kitchen plan");
    Equal("a title with every word, and no line to add", "[Kitchen] [plan]|0", $"{Shown(hits[0].Title)}|{hits[0].Snippet.Count}");
    Find("\"oak worktop\"");
    Equal("a phrase", "plan.md", Names());
    Find("md");
    Equal("a note's extension isn't its name", "", Names());
    // A file of another kind is searched only when a text format plugin says it is text.
    Put("home/notes.json", "{ \"wood\": \"oak beams\" }");
    Put("home/notes.log", "oak in the log");
    Find("oak");
    Equal("another kind of file is found by name only without a plugin", false, hits.Any(x => x.RelativePath?.EndsWith("notes.json") == true));
    var withPlugin = new ProjectSearch(new ProjectContentService(useRecycleBin: false), null, path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    hits.Clear();
    withPlugin.Run(projects, "oak", hits.Add);
    Equal("a file a plugin calls text is searched", true, hits.Any(x => x.RelativePath?.EndsWith("notes.json") == true));
    Equal("and one it doesn't isn't", false, hits.Any(x => x.RelativePath?.EndsWith("notes.log") == true));
    File.Delete(Path.Combine(searched, "home", "notes.json"));
    File.Delete(Path.Combine(searched, "home", "notes.log"));

    Find("renovation");
    Equal("a project by name", "Home Renovation", Names());
    Equal("no words, no results", 0, Find("  ").Found);

    Put("home/long.md", "# Long\n\n" + new string('a', 300) + " walnut " + new string('b', 300));
    Find("walnut");
    var cut = Shown(hits[0].Snippet);
    Equal("a long line is cut around the match", true, cut.StartsWith('…') && cut.EndsWith('…') && cut.Contains("[walnut]") && cut.Length < 180);

    Put("home/huge.txt", "walnut " + new string('x', ProjectContentService.MaxViewableBytes));
    Find("walnut");
    Equal("a file too large to show isn't read", "long.md", Names());

    var online = Put("home/cloud.md", "# Heading in the cloud\n\nwalnut\n");
    File.SetAttributes(online, FileAttributes.Offline);
    if (File.GetAttributes(online).HasFlag(FileAttributes.Offline))
    {
        Equal("a file kept online isn't read", 1, Find("walnut").OnlineOnly);
        Equal("so its text isn't found", "long.md", Names());
        Find("cloud");
        Equal("but its name is", "cloud.md", Names());
        Equal("with no title or line read from it", "[cloud]|0", $"{Shown(hits[0].Title)}|{hits[0].Snippet.Count}");
    }

    for (var i = 0; i <= ProjectSearch.MaxResults; i++)
        Put($"home/many/{i}.txt", "elm");

    var summary = Find("elm");
    Equal("stops at the most it gives", $"{ProjectSearch.MaxResults}|True", $"{hits.Count}|{summary.Stopped}");

    var stop = new CancellationTokenSource();
    stop.Cancel();
    var cancelled = false;
    try
    {
        search.Run(projects, "elm", hits.Add, stop.Token);
    }
    catch (OperationCanceledException)
    {
        cancelled = true;
    }

    Equal("can be called off", true, cancelled);

    // What a search has read is kept, and read again only for a file that has changed.
    var cache = new SearchTextCache();
    var cached = new ProjectSearch(new ProjectContentService(useRecycleBin: false), cache);
    var cachedHits = new List<SearchHit>();
    string Cached(string query)
    {
        cachedHits.Clear();
        cached.Run(projects, query, cachedHits.Add);
        return string.Join(", ", cachedHits.Select(x => x.RelativePath?.Replace('\\', '/') ?? x.Project.Name));
    }

    var before = Cached("walnut");
    Equal("the same words again, from what was kept", before, Cached("walnut"));
    var tool = Put("home/tools.md", "# Tools\n\nwalnut mallet\n");
    Equal("a new file is found", true, Cached("walnut").Contains("tools.md"));
    File.WriteAllText(tool, "# Tools\n\nbeech mallet and a few more words\n");
    File.SetLastWriteTimeUtc(tool, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
    Equal("a file that has changed is read again", false, Cached("walnut").Contains("tools.md"));
    Equal("and its new text is found", true, Cached("beech").Contains("tools.md"));
    cache.Clear();
    Equal("a cleared cache reads again and finds the same", before.Contains("long.md"), Cached("walnut").Contains("long.md"));
    Find("oak");
    Equal("the same results, in the same order, with or without what was kept", Names(), Cached("oak"));
    Equal("and again from what is kept", Names(), Cached("oak"));
}
finally
{
    Directory.Delete(searched, recursive: true);
}

// ----- One file's entry, without listing the folder. -----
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

// ----- Text files that aren't UTF-8 come through a save unchanged. -----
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

// ----- Settings are written whole or not at all. -----
var settingsFolder = Directory.CreateTempSubdirectory("jot-settings-").FullName;
try
{
    var config = new TestConfig(settingsFolder);
    var settings = new SettingsService(config);
    var firstNotes = Directory.CreateDirectory(Path.Combine(settingsFolder, "notes-one")).FullName;
    var secondNotes = Path.Combine(settingsFolder, "notes-two");

    SettingsService ReadBack()
    {
        var again = new SettingsService(config);
        again.Load();
        return again;
    }

    // A temporary file left by an earlier write that was cut short.
    File.WriteAllText(config.SettingsFilePath + ".tmp", "{ half a fi");
    Equal("the notes folder is saved", true, settings.SetNotesRoot(firstNotes).Succeeded);
    Equal("in a file that can be read back", firstNotes, ReadBack().NotesRoot);
    Equal("with no temporary file left", false, File.Exists(config.SettingsFilePath + ".tmp"));

    Equal("a second change is saved too", true, settings.SetNotesRoot(secondNotes).Succeeded);
    Equal("replacing the first", secondNotes, ReadBack().NotesRoot);

    // How often to look for changes made by other programs.
    double Seconds() => ReadBack().OutsideChangeCheckEvery.TotalSeconds;
    Equal("looks every 10 seconds unless told otherwise", 10.0, Seconds());
    File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 30 }");
    Equal("a setting is taken", 30.0, Seconds());
    File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 0 }");
    Equal("never so often that the disk is read all the time", 2.0, Seconds());
    File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 999999 }");
    Equal("or so seldom that changes are never seen", 600.0, Seconds());
    File.WriteAllText(config.SettingsFilePath, "{ \"NotesRoot\": null }");
    Equal("a settings file from before has the usual 10", 10.0, Seconds());

    File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 45 }");
    var exported = Path.Combine(settingsFolder, "exported.json");
    ReadBack().Export(exported);
    Equal("it is exported with the rest", true, File.ReadAllText(exported).Contains("\"OutsideChangeCheckSeconds\": 45"));
    var importing = ReadBack();
    File.WriteAllText(exported, "{ \"OutsideChangeCheckSeconds\": 20 }");
    importing.Import(exported);
    Equal("and imported, and kept", "20|20", $"{importing.OutsideChangeCheckEvery.TotalSeconds}|{Seconds()}");

    // Set from the Administration page.
    var setting = ReadBack();
    Equal("it can be set", true, setting.SetOutsideChangeCheckSeconds(25).Succeeded);
    Equal("and is kept for the next start", "25|25", $"{setting.OutsideChangeCheckSeconds}|{Seconds()}");
    setting.SetOutsideChangeCheckSeconds(1);
    Equal("too short is brought up to the least", 2, setting.OutsideChangeCheckSeconds);
    setting.SetOutsideChangeCheckSeconds(100000);
    Equal("too long is brought down to the most", 600, setting.OutsideChangeCheckSeconds);
    Equal("and the file holds the brought-in value", 600.0, Seconds());
}
finally
{
    Directory.Delete(settingsFolder, recursive: true);
}

// ----- Levels of indentation, to colour. -----
{
    string Depths(string text) => IndentLevels.Of(text) is { } r ? $"{r.Unit}:" + string.Join(",", r.Depth) : "(none)";
    Equal("json laid out in twos", "2:0,1,1,2,1,0", Depths("{\n  \"a\": 1,\n  \"b\": {\n    \"c\": 2\n  }\n}"));
    Equal("a group's closing line is as deep as its opening one", "2:0,1,2,1,0", Depths("{\n  \"a\": [\n    1\n  ]\n}"));
    Equal("fours are one level each", "4:0,1,2,1,0", Depths("<a>\n    <b>\n        <c/>\n    </b>\n</a>"));
    Equal("a list item starts at its dash and its fields are one level in", "2:0,1,2,3,3,1", Depths("a:\n  items:\n    - name: x\n      cost: 1\n      ok: true\n  tags: []"));
    Equal("a blank line is as deep as the shallower line around it", "2:0,1,0,0,0", Depths("a:\n  b: 1\n\n\nc: 2"));
    Equal("a blank line inside a group goes on with it", "2:0,1,1,1", Depths("a:\n  b: 1\n\n  c: 2"));
    Equal("windows line endings", "2:0,1,0", Depths("a:\r\n  b: 1\r\nc: 2"));
    Equal("nothing indented has nothing to colour", "(none)", Depths("a\nb\nc"));
    Equal("an empty text", "(none)", Depths(""));
    Equal("a very long text isn't coloured", "(none)", Depths(string.Join("\n", Enumerable.Repeat("  x", IndentLevels.MaxLines + 1))));
}

// ----- The same plugin in a place and again below it: the copy that reaches furthest is used. -----
{
    // Real plugins, taken from what this test program was built with.
    void CopyPlugin(string name, string intoPlace)
    {
        var target = Path.Combine(intoPlace, "plugins", name);
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, name + ".*").Concat(Directory.GetFiles(AppContext.BaseDirectory, "YamlDotNet.dll")).Concat(Directory.GetFiles(AppContext.BaseDirectory, "HtmlAgilityPack.dll")))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
    }

    string MakeProject(string root, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "project.json"), "{\"Name\":\"" + name + "\"}");
        return folder;
    }

    // Runs discovery and loading on a notes folder, and says what each plugin came to. Nothing is allowed, so no plugin is
    // run (a plugin that was loaded would keep its files open until the program ends); a copy that isn't used is told so first.
    (PluginCatalog Catalog, string Summary) Look(string root)
    {
        var lookConfig = new TestConfig(root);
        var lookSettings = new SettingsService(lookConfig);
        lookSettings.SetNotesRoot(root);
        var lookCatalog = new PluginCatalog(lookConfig, lookSettings, new NoPluginUi(), new PluginLog(new LogFolder(lookConfig, lookSettings)), new NoApprovals());
        lookCatalog.Discover();
        lookCatalog.Load([]);
        string Where(PluginInfo x) => Path.GetRelativePath(root, x.Place.Path).Replace('\\', '/');
        return (lookCatalog, string.Join("; ", lookCatalog.Plugins.Select(x => $"{x.FolderName}@{Where(x)}={x.Status}")));
    }

    const string Text = "Jot.Plugins.CommonTextFormats";
    const string Web = "Jot.Plugins.Html";

    // The notes folder, a project, and a folder in the project all have it.
    var dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
    try
    {
        var alpha = MakeProject(dupRoot, "alpha");
        var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
        var beta = MakeProject(dupRoot, "beta");
        CopyPlugin(Text, dupRoot);
        CopyPlugin(Text, alpha);
        CopyPlugin(Text, docs);
        CopyPlugin(Text, beta);

        var (catalog3, summary3) = Look(dupRoot);
        Equal("the notes folder's copy is used, and the ones below it are not",
            $"{Text}@.=NotAllowed; {Text}@alpha=NotUsed; {Text}@alpha/docs=NotUsed; {Text}@beta=NotUsed", summary3);
        Equal("each unused copy is reported with the one used", $"{dupRoot}|{dupRoot}|{dupRoot}",
            string.Join("|", catalog3.Duplicates.Select(x => x.Kept.Place.Path)));
        Equal("and nobody is asked about them", 1, catalog3.Discover().Count);
        Equal("the one asked about is the notes folder's", dupRoot, catalog3.Discover().Single().Place.Path);
        Equal("an unused copy says why", true, catalog3.Plugins.First(x => x.Status == PluginStatus.NotUsed).Error!.Contains("Notes folder"));
    }
    finally
    {
        Directory.Delete(dupRoot, recursive: true);
    }

    // A project and a folder in it: the project's copy is used. Another project's copy is its own.
    dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
    try
    {
        var alpha = MakeProject(dupRoot, "alpha");
        var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
        var beta = MakeProject(dupRoot, "beta");
        CopyPlugin(Web, alpha);
        CopyPlugin(Web, docs);
        CopyPlugin(Web, beta);

        var (catalog2, summary2) = Look(dupRoot);
        Equal("a project's copy is used over its folder's, and another project's is its own",
            $"{Web}@alpha=NotAllowed; {Web}@alpha/docs=NotUsed; {Web}@beta=NotAllowed", summary2);
        Equal("one is not used, and it says which is", "alpha", Path.GetFileName(catalog2.Duplicates.Single().Kept.Place.Path));
        Equal("the notice names the plugin and the places", true,
            catalog2.Duplicates.Single().Explain(dupRoot).Contains("Project: alpha"));
    }
    finally
    {
        Directory.Delete(dupRoot, recursive: true);
    }

    // Different plugins in different places have nothing to do with each other.
    dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
    try
    {
        var alpha = MakeProject(dupRoot, "alpha");
        var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
        CopyPlugin(Text, alpha);
        CopyPlugin(Web, docs);

        var (catalog1, summary1) = Look(dupRoot);
        Equal("two different plugins are each their own", $"{Text}@alpha=NotAllowed; {Web}@alpha/docs=NotAllowed", summary1);
        Equal("with nothing to report", 0, catalog1.Duplicates.Count);
    }
    finally
    {
        Directory.Delete(dupRoot, recursive: true);
    }
}

// ----- Plugins are asked together, and one that keeps not answering is left out for a while. -----
var pluginRoot = Directory.CreateTempSubdirectory("jot-plugin-asks-").FullName;
try
{
    var pluginConfig = new TestConfig(pluginRoot);
    var pluginSettings = new SettingsService(pluginConfig);
    pluginSettings.SetNotesRoot(pluginRoot);
    var pluginLog = new PluginLog(new LogFolder(pluginConfig, pluginSettings));
    var catalog = new PluginCatalog(pluginConfig, pluginSettings, new NoPluginUi(), pluginLog, new NoApprovals());
    var activity = new PluginActivity();
    var clock = DateTime.UtcNow;
    var dispatcher = new PluginDispatcher(catalog, pluginLog, activity)
    {
        AskLimit = TimeSpan.FromMilliseconds(500),
        ShowAfter = TimeSpan.FromMilliseconds(120),
        BenchTime = TimeSpan.FromMinutes(5),
        Clock = () => clock,
    };

    var place = new PluginPlace(PluginScope.Root, pluginRoot);
    var noteFolder = Path.Combine(pluginRoot, "house");
    var saving = new NoteSavingArgs("House", noteFolder, "plan.md", Path.Combine(noteFolder, "plan.md"), false);

    LoadedPlugin Load(TestPlugin plugin) => new(plugin, nameof(TestPlugin), new PluginInfo(
        Path.Combine(pluginRoot, "plugins", plugin.Name), plugin.Name, null, PluginStatus.Loaded, null,
        PluginLoader.FindOverriddenHooks(typeof(TestPlugin)), [], place));

    var waits = new List<PluginWait?>();
    var waitTexts = new List<string?>();
    var notices = new List<string>();
    activity.WaitChanged += wait => { lock (waits) { waits.Add(wait); waitTexts.Add(wait?.Text); } };
    activity.Noticed += notice => { lock (notices) notices.Add(notice.Message); };

    // Answers that come quickly are never shown. The first call is made once beforehand, so the machine's warming up
    // isn't counted as waiting.
    var quick = new TestPlugin("Quick", TimeSpan.Zero);
    catalog.Active = [Load(quick)];
    dispatcher.NoteSavingAsync(saving).AsTask().Wait();
    waits.Clear();
    waitTexts.Clear();
    Equal("a quick plugin has no objection", null, dispatcher.NoteSavingAsync(saving).AsTask().Result);
    Equal("and the footer is never told", 0, waits.Count);

    // A slow one is shown while it is waited for, and is gone when it answers.
    var slow = new TestPlugin("Slow", TimeSpan.FromMilliseconds(200), veto: "Not today.");
    catalog.Active = [Load(slow)];
    var vetoed = dispatcher.NoteSavingAsync(saving).AsTask().Result;
    Equal("a slow plugin's no is passed on", "Slow: Not today.", vetoed?.Message);
    Equal("the footer was told when it began and when it ended", true, waits.Count >= 2 && waits[0] is not null && waits[^1] is null);
    Equal("and said who and what for", "Waiting for Slow before saving…", waitTexts[0]);

    // They are asked together, and the first no in load order wins.
    waits.Clear();
    var first = new TestPlugin("First", TimeSpan.FromMilliseconds(250));
    var second = new TestPlugin("Second", TimeSpan.FromMilliseconds(250), veto: "No from the second.");
    var third = new TestPlugin("Third", TimeSpan.FromMilliseconds(250), veto: "No from the third.");
    catalog.Active = [Load(first), Load(second), Load(third)];
    var clockStart = System.Diagnostics.Stopwatch.StartNew();
    var together = dispatcher.NoteSavingAsync(saving).AsTask().Result;
    clockStart.Stop();
    Equal("the first no in load order wins", "Second: No from the second.", together?.Message);
    Equal("and they were asked together, not one after another", true, clockStart.ElapsedMilliseconds < 650);
    Equal("every one was asked", "1 1 1", $"{first.Asked} {second.Asked} {third.Asked}");

    // The user can stop waiting.
    waits.Clear();
    notices.Clear();
    var stuck = new TestPlugin("Stuck", TimeSpan.FromSeconds(30));
    var patient = new PluginDispatcher(catalog, pluginLog, activity) { AskLimit = TimeSpan.FromSeconds(20), ShowAfter = TimeSpan.FromMilliseconds(60), Clock = () => clock };
    catalog.Active = [Load(stuck)];
    activity.WaitChanged += wait => wait?.Skip();
    clockStart.Restart();
    var skipped = patient.NoteSavingAsync(saving).AsTask().Result;
    clockStart.Stop();
    Equal("skipping lets the action go ahead", null, skipped);
    Equal("without waiting out the time limit", true, clockStart.ElapsedMilliseconds < 5000);
    Equal("and says so", true, notices.Count == 1 && notices[0].Contains("you stopped waiting"));

    // A plugin that misses answers twice in a row is left out, and asked again later.
    var hung = new TestPlugin("Hung", TimeSpan.FromSeconds(30));
    var benchActivity = new PluginActivity();
    var benchNotices = new List<string>();
    benchActivity.Noticed += notice => benchNotices.Add(notice.Message);
    var steady = new PluginDispatcher(catalog, pluginLog, benchActivity)
    {
        AskLimit = TimeSpan.FromMilliseconds(200),
        ShowAfter = TimeSpan.FromSeconds(10),
        BenchTime = TimeSpan.FromMinutes(5),
        Clock = () => clock,
    };
    catalog.Active = [Load(hung)];

    Equal("a plugin that doesn't answer is no objection", null, steady.NoteSavingAsync(saving).AsTask().Result);
    Equal("and the first miss says so", true, benchNotices.Count == 1 && benchNotices[0].Contains("didn't answer within 0.2 seconds") && benchNotices[0].Contains("went ahead without it"));
    Equal("the second is skipped from then on", null, steady.NoteSavingAsync(saving).AsTask().Result);
    Equal("and says for how long", true, benchNotices.Count == 2 && benchNotices[1].Contains("skipped for 5 minutes"));
    Equal("it was asked both times", 2, hung.Asked);

    clockStart.Restart();
    steady.NoteSavingAsync(saving).AsTask().Wait();
    clockStart.Stop();
    Equal("while it is left out it isn't asked", 2, hung.Asked);

    clock += TimeSpan.FromMinutes(6);
    hung.Delay = TimeSpan.Zero;
    steady.NoteSavingAsync(saving).AsTask().Wait();
    Equal("after the time it is asked again", 3, hung.Asked);

    hung.Delay = TimeSpan.FromSeconds(30);
    steady.NoteSavingAsync(saving).AsTask().Wait();
    steady.NoteSavingAsync(saving).AsTask().Wait();
    Equal("and one answer in time wipes the slate, so one miss doesn't bench it", 5, hung.Asked);

    // What a plugin says it did is passed on, cleaned up, and nothing is said when it did nothing.
    var told = new List<PluginReport>();
    var reportActivity = new PluginActivity();
    reportActivity.Reported += report => { lock (told) told.Add(report); };
    var reporting = new PluginDispatcher(catalog, pluginLog, reportActivity);
    var doer = new ReportingPlugin("Doer");
    catalog.Active = [LoadReporting(doer)];
    var updated = new NoteArgs("House", noteFolder, "plan.md", Path.Combine(noteFolder, "plan.md"));

    LoadedPlugin LoadReporting(ReportingPlugin plugin) => new(plugin, nameof(ReportingPlugin), new PluginInfo(
        Path.Combine(pluginRoot, "plugins", plugin.Name), plugin.Name, null, PluginStatus.Loaded, null,
        PluginLoader.FindOverriddenHooks(typeof(ReportingPlugin)), [], place));

    void Update(string? says)
    {
        doer.Says = says;
        var before = doer.Called;
        reporting.NoteUpdated(updated);
        SpinWait.SpinUntil(() => doer.Called > before, 3000);
        Thread.Sleep(80);
    }

    Update("Added a line to Activity");
    Equal("what a plugin did is passed on with its name", "Doer|Added a line to Activity", told.Count == 1 ? $"{told[0].PluginName}|{told[0].What}" : $"{told.Count} reports");
    Update(null);
    Update("   ");
    Equal("nothing is said when it did nothing, or nothing in words", 1, told.Count);
    Update("Two lines\nand a break");
    Equal("line breaks become spaces", "Two lines and a break", told[^1].What);
    Update(new string('x', 500));
    Equal("a long report is cut", PluginActivity.LongestReport, told[^1].What.Length);
    Equal("and ends with a mark that it was", '…', told[^1].What[^1]);
}
finally
{
    Directory.Delete(pluginRoot, recursive: true);
}

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

sealed class TestConfig(string folder) : IAppConfig
{
    public string DataLocation => folder;

    public string SettingsFilePath => Path.Combine(folder, "settings.json");

    public string SuggestedNotesRoot => Path.Combine(folder, "suggested");

    public Version Version => new(1, 0);
}

sealed class TestPlugin(string name, TimeSpan delay, string? veto = null) : IJotPlugin
{
    public int Asked;

    public TimeSpan Delay { get; set; } = delay;

    public string Name => name;

    public async ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct)
    {
        Interlocked.Increment(ref Asked);
        await Task.Delay(Delay, ct);
        return veto is null ? null : new Veto(veto);
    }
}

sealed class NoPluginUi : IPluginUi
{
    public void ShowMessage(string pluginName, string message) { }

    public void RefreshProject() { }

    public void RefreshFolder(string fullPath) { }
}

sealed class NoApprovals : IPluginApprovals
{
    public string FilePath => string.Empty;

    public ApprovalState StateOf(string folderPath, string? fingerprint) => ApprovalState.Approved;

    public bool IsApproved(string folderPath, string? fingerprint) => true;

    public bool Approve(IEnumerable<PluginApproval> approvals) => true;

    public bool Forget(string folderPath) => true;
}

sealed class ReportingPlugin(string name) : IJotPlugin
{
    public int Called;

    public string? Says { get; set; }

    public string Name => name;

    public ValueTask<Report?> NoteUpdatedAsync(NoteArgs e, CancellationToken ct)
    {
        var says = Says;
        Interlocked.Increment(ref Called);
        return ValueTask.FromResult(says is null ? null : new Report(says));
    }
}
