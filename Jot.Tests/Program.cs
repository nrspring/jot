using System.Globalization;
using Jot.Services.Notes;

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

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
