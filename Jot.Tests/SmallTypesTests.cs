using System.Collections.ObjectModel;

namespace Jot.Tests;

public class SmallTypesTests
{
    // ----- Operation results -----

    [Fact]
    public void A_success_has_no_reason_unless_it_is_given_a_note()
    {
        Assert.Equal((true, null), (OperationResult.Success().Succeeded, OperationResult.Success().Reason));
        Assert.Equal((true, "done differently"), (OperationResult.Success("done differently").Succeeded, OperationResult.Success("done differently").Reason));
        Assert.Null(OperationResult.Success(null).Reason);
    }

    [Fact]
    public void A_refusal_carries_its_reason()
    {
        var refused = OperationResult.Refused("No.");

        Assert.False(refused.Succeeded);
        Assert.Equal("No.", refused.Reason);
    }

    [Fact]
    public void Results_with_the_same_content_are_equal()
    {
        Assert.Equal(OperationResult.Success(), OperationResult.Success());
        Assert.Equal(OperationResult.Refused("x"), OperationResult.Refused("x"));
        Assert.NotEqual(OperationResult.Refused("x"), OperationResult.Refused("y"));
        Assert.NotEqual(OperationResult.Success(), OperationResult.Refused("x"));
    }

    // ----- File kinds -----

    [Theory]
    [InlineData("plan.md", FileKind.Note)]
    [InlineData("PLAN.MD", FileKind.Note)]
    [InlineData("a/b/plan.md", FileKind.Note)]
    [InlineData("a\\b\\plan.md", FileKind.Note)]
    [InlineData("list.txt", FileKind.Text)]
    [InlineData("LIST.TXT", FileKind.Text)]
    [InlineData("a.png", FileKind.Image)]
    [InlineData("a.PNG", FileKind.Image)]
    [InlineData("a.jpg", FileKind.Image)]
    [InlineData("a.jpeg", FileKind.Image)]
    [InlineData("a.JPEG", FileKind.Image)]
    [InlineData("a.pdf", FileKind.Pdf)]
    [InlineData("a.PDF", FileKind.Pdf)]
    [InlineData("a.xlsx", FileKind.Spreadsheet)]
    [InlineData("a.xlsm", FileKind.Spreadsheet)]
    [InlineData("a.html", FileKind.Html)]
    [InlineData("a.HTM", FileKind.Html)]
    [InlineData("a.md.txt", FileKind.Text)]
    [InlineData("a.txt.md", FileKind.Note)]
    [InlineData("a.gif", FileKind.Other)]
    [InlineData("a.xls", FileKind.Other)]
    [InlineData("a.docx", FileKind.Other)]
    [InlineData("README", FileKind.Other)]
    [InlineData("trailing.", FileKind.Other)]
    [InlineData("", FileKind.Other)]
    public void A_file_kind_is_told_by_its_ending(string name, FileKind expected) =>
        Assert.Equal(expected, FileKinds.Of(name));

    [Fact]
    public void No_name_is_no_known_kind() =>
        Assert.Equal(FileKind.Other, FileKinds.Of(null));

    // ----- Merging a list -----

    sealed class Item(string key, string text)
    {
        public string Key { get; } = key;

        public string Text { get; set; } = text;

        public override string ToString() => Key;
    }

    static ObservableCollection<Item> Merge(ObservableCollection<Item> items, IReadOnlyList<(string Key, string Text)> wanted, Func<Item, bool>? keepStill = null)
    {
        ListMerge.Apply(items, wanted, x => x.Key, x => x.Key, x => new Item(x.Key, x.Text), (item, entry) => item.Text = entry.Text, keepStill);
        return items;
    }

    static string Keys(IEnumerable<Item> items) => string.Join(',', items.Select(x => x.Key));

    static (string, string)[] Wanted(params string[] keys) => keys.Select(x => (x, x.ToUpperInvariant())).ToArray();

    [Fact]
    public void An_empty_list_is_filled_in_order()
    {
        var items = Merge([], Wanted("a", "b", "c"));

        Assert.Equal("a,b,c", Keys(items));
        Assert.Equal("A,B,C", string.Join(',', items.Select(x => x.Text)));
    }

    [Fact]
    public void A_list_wanted_empty_is_emptied()
    {
        var items = Merge([new Item("a", ""), new Item("b", "")], Wanted());

        Assert.Empty(items);
    }

    [Fact]
    public void What_is_still_there_is_taken_up_to_date_and_stays_the_same_object()
    {
        var a = new Item("a", "old");
        var items = new ObservableCollection<Item> { a };

        Merge(items, [("a", "new")]);

        Assert.Same(a, items.Single());
        Assert.Equal("new", a.Text);
    }

    [Fact]
    public void New_things_are_put_where_they_belong()
    {
        var items = new ObservableCollection<Item> { new("a", ""), new("c", "") };

        Merge(items, Wanted("a", "b", "c", "d"));

        Assert.Equal("a,b,c,d", Keys(items));
    }

    [Fact]
    public void Things_that_have_gone_are_taken_out_and_those_left_are_the_same_objects()
    {
        var a = new Item("a", "");
        var c = new Item("c", "");
        var items = new ObservableCollection<Item> { a, new("b", ""), c };

        Merge(items, Wanted("a", "c"));

        Assert.Equal([a, c], items);
    }

    [Theory]
    [InlineData("c,b,a")]
    [InlineData("b,c,a")]
    [InlineData("a,c,b")]
    [InlineData("c,a,x,b")]
    [InlineData("x,y,a,b,c")]
    public void A_list_is_put_in_the_order_wanted(string order)
    {
        var items = new ObservableCollection<Item> { new("a", ""), new("b", ""), new("c", "") };

        Merge(items, Wanted(order.Split(',')));

        Assert.Equal(order, Keys(items));
    }

    [Fact]
    public void An_unchanged_list_raises_no_events()
    {
        var items = new ObservableCollection<Item> { new("a", "A"), new("b", "B") };
        var events = 0;
        items.CollectionChanged += (_, _) => events++;

        Merge(items, Wanted("a", "b"));

        Assert.Equal(0, events);
    }

    [Fact]
    public void The_item_to_keep_still_is_never_moved()
    {
        var items = new ObservableCollection<Item> { new("a", ""), new("b", ""), new("c", ""), new("d", "") };
        var moved = new List<string>();
        items.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move)
                moved.AddRange(e.OldItems!.Cast<Item>().Select(x => x.Key));
        };

        Merge(items, Wanted("d", "c", "b", "a"), x => x.Key == "b");

        Assert.Equal("d,c,b,a", Keys(items));
        Assert.DoesNotContain("b", moved);
    }

    // ----- Indentation levels -----

    static string Depths(string text) => IndentLevels.Of(text) is { } r ? $"{r.Unit}:" + string.Join(",", r.Depth) : "(none)";

    [Fact]
    public void A_tab_counts_as_four_spaces()
    {
        Assert.Equal("4:0,1,2", Depths("a\n\tb\n\t\tc"));
    }

    [Fact]
    public void The_smallest_indent_is_one_level()
    {
        Assert.Equal("3:0,1,2,1", Depths("a\n   b\n      c\n   d"));
        Assert.Equal("2:0,1,2", Depths("a\n  b\n    c"));
    }

    [Fact]
    public void An_indent_that_is_not_a_whole_number_of_levels_rounds_down()
    {
        Assert.Equal("2:0,1,1,2", Depths("a\n  b\n   c\n    d"));
    }

    [Fact]
    public void Very_deep_levels_stop_at_the_deepest()
    {
        var text = "a\n" + string.Join("\n", Enumerable.Range(1, 40).Select(i => new string(' ', i * 2) + "x"));

        var result = IndentLevels.Of(text)!;

        Assert.Equal(IndentLevels.MaxDepth, result.Depth.Max());
        Assert.Equal(IndentLevels.MaxDepth, result.Depth[^1]);
    }

    [Fact]
    public void Blank_lines_at_the_ends_and_with_only_spaces_take_the_shallower_neighbour()
    {
        Assert.Equal("2:0,1,0,0", Depths("a:\n  b\n\n"));
        Assert.Equal("2:0,1", Depths("\n  a"));
        Assert.Equal("2:0,0,1", Depths("a:\n     \n  b"));
    }

    [Fact]
    public void One_line_or_a_line_that_is_all_indent_has_nothing_to_show()
    {
        Assert.Equal("(none)", Depths("only one line"));
        Assert.Equal("(none)", Depths("   \n   \n"));
    }

    [Fact]
    public void The_most_lines_allowed_are_coloured()
    {
        var text = "a\n" + string.Join("\n", Enumerable.Repeat("  x", IndentLevels.MaxLines - 1));

        Assert.NotNull(IndentLevels.Of(text));
    }

    // ----- Search text kept between searches -----

    static FileInfo File_(Check.TempFolder folder, string name, string text)
    {
        var path = folder.Put(name, text);
        return new FileInfo(path);
    }

    [Fact]
    public void A_heading_is_read_once_while_the_file_is_as_it_was()
    {
        using var folder = new Check.TempFolder();
        var file = File_(folder, "a.md", "# Title");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read(FileInfo f) { reads++; return "Title"; }

        Assert.Equal("Title", cache.Heading(file, Read));
        Assert.Equal("Title", cache.Heading(file, Read));
        Assert.Equal(1, reads);
    }

    [Fact]
    public void A_heading_that_is_none_is_kept_too()
    {
        using var folder = new Check.TempFolder();
        var file = File_(folder, "a.md", "no heading");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read(FileInfo f) { reads++; return null; }

        Assert.Null(cache.Heading(file, Read));
        Assert.Null(cache.Heading(file, Read));
        Assert.Equal(1, reads);
    }

    [Fact]
    public void A_file_that_changed_is_read_again()
    {
        using var folder = new Check.TempFolder();
        var path = folder.Put("a.md", "one");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read() { reads++; return "text"; }

        cache.Text(new FileInfo(path), Read);
        File.WriteAllText(path, "one and more");
        cache.Text(new FileInfo(path), Read);

        Assert.Equal(2, reads);
    }

    [Fact]
    public void A_file_with_a_new_time_but_the_same_size_is_read_again()
    {
        using var folder = new Check.TempFolder();
        var path = folder.Put("a.md", "same");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read() { reads++; return "text"; }

        cache.Text(new FileInfo(path), Read);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
        cache.Text(new FileInfo(path), Read);

        Assert.Equal(2, reads);
    }

    [Fact]
    public void Text_that_could_not_be_read_is_not_kept()
    {
        using var folder = new Check.TempFolder();
        var file = File_(folder, "a.md", "x");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read() { reads++; return null; }

        Assert.Null(cache.Text(file, Read));
        Assert.Null(cache.Text(file, Read));
        Assert.Equal(2, reads);
    }

    [Fact]
    public void Clearing_makes_everything_be_read_again()
    {
        using var folder = new Check.TempFolder();
        var file = File_(folder, "a.md", "x");
        var cache = new SearchTextCache();
        var reads = 0;
        string? Read() { reads++; return "text"; }

        cache.Text(file, Read);
        cache.Clear();
        cache.Text(file, Read);

        Assert.Equal(2, reads);
    }

    [Fact]
    public void Different_files_are_kept_apart()
    {
        using var folder = new Check.TempFolder();
        var one = File_(folder, "one.md", "1");
        var two = File_(folder, "two.md", "2");
        var cache = new SearchTextCache();

        Assert.Equal("first", cache.Text(one, () => "first"));
        Assert.Equal("second", cache.Text(two, () => "second"));
        Assert.Equal("first", cache.Text(one, () => "other"));
    }

    [Fact]
    public void Past_the_most_it_keeps_the_newest_and_lets_go_of_the_rest()
    {
        using var folder = new Check.TempFolder();
        var one = File_(folder, "one.md", "1");
        var two = File_(folder, "two.md", "2");
        var cache = new SearchTextCache();
        var firstReads = 0;

        cache.Text(one, () => { firstReads++; return new string('a', 10_000_000); });
        cache.Text(two, () => new string('b', 7_000_000));
        cache.Text(one, () => { firstReads++; return "again"; });

        Assert.Equal(2, firstReads);
        // The newer one is still there: asking again does not read it.
        Assert.Equal(7_000_000, cache.Text(two, () => "would be read again")!.Length);
    }
}
