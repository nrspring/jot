namespace Jot.Tests;

public class MarkdownTableMoreTests
{
    static MarkdownTable Table(string text = "| n | v |\n|--|--:|\n| b | 10 |\n| a | 9 |\n| c |  |") => Read(text);

    // ----- Alignment -----

    [Theory]
    [InlineData("|---|", ColumnAlignment.None)]
    [InlineData("|:---|", ColumnAlignment.Left)]
    [InlineData("|---:|", ColumnAlignment.Right)]
    [InlineData("|:---:|", ColumnAlignment.Center)]
    [InlineData("| :-: |", ColumnAlignment.Center)]
    [InlineData("|:-|", ColumnAlignment.Left)]
    public void A_dividers_colons_say_how_a_column_is_lined_up(string divider, ColumnAlignment expected) =>
        Assert.Equal(expected, Read("| a |\n" + divider + "\n| 1 |").Alignment(0));

    [Theory]
    [InlineData(ColumnAlignment.None, "| ---- |")]
    [InlineData(ColumnAlignment.Left, "| :--- |")]
    [InlineData(ColumnAlignment.Right, "| ---: |")]
    [InlineData(ColumnAlignment.Center, "| :--: |")]
    public void Each_alignment_is_written_as_its_divider(ColumnAlignment alignment, string divider)
    {
        var table = Read("| name |\n|---|\n| x |");
        table.Align(0, alignment);

        Assert.Equal(divider, table.Write()[1]);
    }

    [Fact]
    public void A_table_is_lined_up_to_its_widest_cell_in_each_column()
    {
        var written = Read("| a | b |\n|-|-|\n| long cell | x |").Write();

        Assert.Equal(["| a         | b   |", "| --------- | --- |", "| long cell | x   |"], written);
    }

    [Fact]
    public void Wide_characters_do_not_stop_the_table_reading_back_the_same()
    {
        var table = Read("| 名前 | 😀 |\n|--|--|\n| 日本語 | x |");

        Assert.Equal(Cells(table), Cells(Read(Write(table))));
    }

    // ----- Rows -----

    [Fact]
    public void A_row_inserted_past_the_end_goes_last()
    {
        var table = Table();

        table.InsertRow(99);

        Assert.Equal("n,v;b,10;a,9;c,;,", Cells(table));
    }

    [Fact]
    public void A_row_is_inserted_in_the_middle()
    {
        var table = Table();

        table.InsertRow(2);

        Assert.Equal("n,v;b,10;,;a,9;c,", Cells(table));
    }

    [Fact]
    public void The_headings_cannot_be_deleted_and_a_row_that_is_not_there_changes_nothing()
    {
        var table = Table();

        table.DeleteRow(0);
        table.DeleteRow(-1);
        table.DeleteRow(50);

        Assert.Equal("n,v;b,10;a,9;c,", Cells(table));
    }

    [Fact]
    public void A_deleted_row_is_gone()
    {
        var table = Table();

        table.DeleteRow(2);

        Assert.Equal("n,v;b,10;c,", Cells(table));
    }

    [Fact]
    public void A_copy_of_the_headings_is_the_first_row_under_them()
    {
        var table = Table();

        table.DuplicateRow(0);

        Assert.Equal("n,v;n,v;b,10;a,9;c,", Cells(table));
    }

    [Theory]
    [InlineData(1, 1, true, "n,v;a,9;b,10;c,")]
    [InlineData(2, -1, true, "n,v;a,9;b,10;c,")]
    [InlineData(2, 1, true, "n,v;b,10;c,;a,9")]
    [InlineData(1, -1, false, "n,v;b,10;a,9;c,")]
    [InlineData(3, 1, false, "n,v;b,10;a,9;c,")]
    [InlineData(0, 1, false, "n,v;b,10;a,9;c,")]
    [InlineData(2, 5, false, "n,v;b,10;a,9;c,")]
    [InlineData(9, -1, false, "n,v;b,10;a,9;c,")]
    public void A_row_moves_up_or_down_but_not_past_the_headings_or_the_end(int index, int by, bool moved, string expected)
    {
        var table = Table();

        Assert.Equal(moved, table.MoveRow(index, by));
        Assert.Equal(expected, Cells(table));
    }

    // ----- Columns -----

    [Fact]
    public void A_column_is_inserted_at_either_end_and_clamped()
    {
        var table = Table();

        table.InsertColumn(0);
        table.InsertColumn(99);

        Assert.Equal(",n,v,;,b,10,;,a,9,;,c,,", Cells(table));
        Assert.Equal(4, table.ColumnCount);
    }

    [Fact]
    public void A_new_column_has_no_alignment_and_does_not_disturb_the_others()
    {
        var table = Table();

        table.InsertColumn(0);

        Assert.Equal([ColumnAlignment.None, ColumnAlignment.None, ColumnAlignment.Right], Enumerable.Range(0, 3).Select(table.Alignment));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    public void A_column_that_is_not_there_is_not_deleted(int index)
    {
        var table = Table();

        table.DeleteColumn(index);

        Assert.Equal(2, table.ColumnCount);
    }

    [Fact]
    public void A_column_is_deleted_with_its_alignment()
    {
        var table = Table();

        table.DeleteColumn(0);

        Assert.Equal("v;10;9;", Cells(table));
        Assert.Equal(ColumnAlignment.Right, table.Alignment(0));
    }

    [Fact]
    public void A_duplicated_column_keeps_the_alignment_of_the_original()
    {
        var table = Table();

        table.DuplicateColumn(1);

        Assert.Equal("n,v,v;b,10,10;a,9,9;c,,", Cells(table));
        Assert.Equal(ColumnAlignment.Right, table.Alignment(2));
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(5, -1)]
    public void A_column_does_not_move_off_either_end(int index, int by)
    {
        var table = Table();

        Assert.False(table.MoveColumn(index, by));
        Assert.Equal("n,v;b,10;a,9;c,", Cells(table));
    }

    // ----- Sorting -----

    [Fact]
    public void A_column_of_numbers_sorts_as_numbers_not_as_text()
    {
        var table = Read("| n |\n|--|\n| 10 |\n| 9 |\n| 100 |\n| 2 |");

        table.Sort(0, false);

        Assert.Equal("n;2;9;10;100", Cells(table));
    }

    [Fact]
    public void Percentages_and_signs_count_as_numbers()
    {
        var table = Read("| n |\n|--|\n| 50% |\n| -5 |\n| 7.5 |");

        table.Sort(0, false);

        Assert.Equal("n;-5;7.5;50%", Cells(table));
    }

    [Fact]
    public void A_column_with_a_word_in_it_sorts_as_text_ignoring_case()
    {
        var table = Read("| n |\n|--|\n| banana |\n| Apple |\n| cherry |\n| 10 |");

        table.Sort(0, false);

        Assert.Equal("n;10;Apple;banana;cherry", Cells(table));
    }

    [Fact]
    public void Descending_reverses_the_order_but_empty_cells_stay_last()
    {
        var table = Read("| n | k |\n|--|--|\n| a | 1 |\n| b |  |\n| c | 3 |");

        table.Sort(1, true);

        Assert.Equal("n,k;c,3;a,1;b,", Cells(table));
    }

    [Fact]
    public void Rows_that_are_equal_keep_their_order()
    {
        var table = Read("| n | k |\n|--|--|\n| first | 1 |\n| second | 1 |\n| third | 0 |\n| fourth | 1 |");

        table.Sort(1, false);

        Assert.Equal("n,k;third,0;first,1;second,1;fourth,1", Cells(table));
    }

    [Fact]
    public void Sorting_never_moves_the_headings()
    {
        var table = Read("| z |\n|--|\n| b |\n| a |");

        table.Sort(0, false);

        Assert.Equal("z;a;b", Cells(table));
    }

    // ----- Parts and cells -----

    [Fact]
    public void A_part_ignores_rows_and_columns_that_are_not_there_and_repeats()
    {
        var part = Table().Part([1, 1, 99, -4], [1, 1, 7, -1]);

        Assert.Equal("v;10", Cells(part));
    }

    [Fact]
    public void A_part_with_no_columns_left_is_empty_of_columns()
    {
        Assert.Equal(0, Table().Part([1], [9]).ColumnCount);
    }

    [Fact]
    public void A_table_made_from_cells_lines_numbers_up_on_the_right()
    {
        List<IReadOnlyList<string>> cells =
        [
            ["name", "qty", "price", "mixed"],
            ["nut", "2", "$1.50", "1"],
            ["bolt", "10", "", "x"],
        ];

        var table = MarkdownTable.FromCells(cells);

        // Money counts as a number too, and a column with a word in it does not.
        Assert.Equal([ColumnAlignment.None, ColumnAlignment.Right, ColumnAlignment.Right, ColumnAlignment.None],
            Enumerable.Range(0, 4).Select(table.Alignment));
    }

    [Fact]
    public void A_table_made_from_uneven_cells_is_filled_out_and_trimmed()
    {
        List<IReadOnlyList<string>> cells = [["a", "b", "c"], ["  1  "], ["2", "3"]];

        Assert.Equal("a,b,c;1,,;2,3,", Cells(MarkdownTable.FromCells(cells)));
    }

    [Fact]
    public void A_table_made_from_cells_keeps_a_line_break_inside_a_cell()
    {
        List<IReadOnlyList<string>> cells = [["a"], ["one\r\ntwo"]];

        Assert.Equal("one\ntwo", MarkdownTable.FromCells(cells)[1, 0]);
    }

    [Fact]
    public void A_cell_with_a_line_break_is_written_with_a_break_tag_and_read_back()
    {
        List<IReadOnlyList<string>> cells = [["a"], ["one\ntwo"]];
        var written = Write(MarkdownTable.FromCells(cells));

        Assert.Contains("one<br>two", written);
        Assert.Equal("one\ntwo", Read(written)[1, 0]);
    }

    // ----- Pasting cells -----

    [Fact]
    public void A_block_pasted_inside_the_table_overwrites_only_where_it_lands()
    {
        var table = Read("| a | b | c |\n|--|--|--|\n| 1 | 2 | 3 |\n| 4 | 5 | 6 |");

        table.Paste(2, 1, [["x", "y"]]);

        Assert.Equal("a,b,c;1,2,3;4,x,y", Cells(table));
    }

    [Fact]
    public void A_block_over_the_headings_replaces_them()
    {
        var table = Read("| a | b |\n|--|--|\n| 1 | 2 |");

        table.Paste(0, 0, [["x", "y"]]);

        Assert.Equal("x,y;1,2", Cells(table));
    }

    [Fact]
    public void A_block_off_the_right_and_bottom_adds_columns_and_rows()
    {
        var table = Read("| a |\n|--|\n| 1 |");

        table.Paste(1, 0, [["p", "q"], ["r", "s"], ["t", "u"]]);

        Assert.Equal("a,;p,q;r,s;t,u", Cells(table));
    }

    [Fact]
    public void An_uneven_block_pastes_each_row_as_far_as_it_goes()
    {
        var table = Read("| a | b | c |\n|--|--|--|\n| 1 | 2 | 3 |");

        table.Paste(1, 0, [["x"], ["y", "z"]]);

        Assert.Equal("a,b,c;x,2,3;y,z,", Cells(table));
    }

    [Fact]
    public void An_empty_block_changes_nothing()
    {
        var table = Table();

        table.Paste(1, 0, []);

        Assert.Equal("n,v;b,10;a,9;c,", Cells(table));
    }

    // ----- Finding tables in notes -----

    [Fact]
    public void Every_table_of_a_note_is_found_with_where_it_starts_and_how_long_it_is()
    {
        var lines = Lines("intro\n\n| a |\n|---|\n| 1 |\n\ntext\n\n| b | c |\n|---|---|");

        var found = MarkdownTable.FindAll(lines).ToList();

        Assert.Equal([(2, 3), (8, 2)], found.Select(x => (x.FirstLine, x.LineCount)));
    }

    [Fact]
    public void A_note_with_no_table_has_none_to_find()
    {
        Assert.Empty(MarkdownTable.FindAll(Lines("just\nwords\nhere | with a bar")));
    }

    [Fact]
    public void A_table_in_a_list_or_with_a_blank_line_inside_ends_where_the_rows_end()
    {
        var lines = Lines("| a |\n|---|\n| 1 |\n\n| 2 |");

        Assert.Equal(3, MarkdownTable.Find(lines, 0)!.LineCount);
    }

    [Fact]
    public void A_table_can_be_found_from_any_of_its_lines()
    {
        var lines = Lines("x\n| a |\n|---|\n| 1 |\n| 2 |\ny");

        Assert.All(new[] { 1, 2, 3, 4 }, line => Assert.Equal(1, MarkdownTable.Find(lines, line)!.FirstLine));
        Assert.Null(MarkdownTable.Find(lines, 0));
        Assert.Null(MarkdownTable.Find(lines, 5));
        Assert.Null(MarkdownTable.Find(lines, -1));
        Assert.Null(MarkdownTable.Find(lines, 99));
    }

    [Fact]
    public void The_prefix_of_a_quoted_and_indented_table_is_kept_on_every_line()
    {
        var table = Read(">   | a |\n>   |---|\n>   | 1 |");

        Assert.All(table.Write(), x => Assert.StartsWith(">   | ", x));
    }

    // ----- Copied cells -----

    [Theory]
    [InlineData("", "(text)")]
    [InlineData("no tabs here", "(text)")]
    [InlineData("a\tb", "a,b")]
    [InlineData("a\tb\r\n", "a,b")]
    [InlineData("a\tb\nc\td", "a,b;c,d")]
    [InlineData("a\tb\n\nc\td", "a,b;;c,d")]
    [InlineData("\"a\tb\"\tc", "a\tb,c")]
    public void Copied_text_is_split_into_cells(string text, string expected) =>
        Assert.Equal(expected, Copied(text));

    // ----- Spreadsheet cells -----

    [Theory]
    [InlineData("Biff12", true)]
    [InlineData("Biff8", true)]
    [InlineData("Biff5", true)]
    [InlineData("XML Spreadsheet", true)]
    [InlineData("xml spreadsheet", true)]
    [InlineData("BIFF8", true)]
    [InlineData("CSV", false)]
    [InlineData("Text", false)]
    [InlineData("", false)]
    public void Only_the_formats_a_spreadsheet_offers_say_it_was_copied_from_one(string format, bool expected) =>
        Assert.Equal(expected, CopiedCells.IsSpreadsheetFormat(format));

    [Fact]
    public void Plain_text_is_never_cells()
    {
        Assert.Null(CopiedCells.Read("hello", fromSpreadsheet: true));
        Assert.Null(CopiedCells.Read("hello", fromSpreadsheet: false));
        Assert.Null(CopiedCells.Read("", fromSpreadsheet: true));
    }

    [Fact]
    public void Cells_from_a_spreadsheet_have_every_row_the_same_length()
    {
        var rows = CopiedCells.Read("a\tb\tc\r\n1\r\n2\t3\r\n", fromSpreadsheet: true)!;

        Assert.All(rows, x => Assert.Equal(3, x.Count));
        Assert.Equal(["a", "b", "c"], rows[0]);
        Assert.Equal(["1", "", ""], rows[1]);
    }

    [Fact]
    public void Empty_rows_and_columns_at_the_end_are_left_off()
    {
        var rows = CopiedCells.Read("a\tb\t\t\r\n1\t2\t\t\r\n\t\t\t\r\n\t\t\t\r\n", fromSpreadsheet: true)!;

        Assert.Equal([["a", "b"], ["1", "2"]], rows);
    }

    [Fact]
    public void Without_a_spreadsheet_a_block_must_be_even_and_at_least_two_by_two()
    {
        Assert.NotNull(CopiedCells.Read("a\tb\nc\td", fromSpreadsheet: false));
        Assert.Null(CopiedCells.Read("a\tb", fromSpreadsheet: false));
        Assert.Null(CopiedCells.Read("a\nb", fromSpreadsheet: false));
        Assert.Null(CopiedCells.Read("a\tb\nc", fromSpreadsheet: false));
    }

    [Fact]
    public void Code_that_starts_every_line_with_a_tab_is_not_cells()
    {
        Assert.Null(CopiedCells.Read("\tif (x)\n\t\treturn;\n", fromSpreadsheet: false));
    }
}
