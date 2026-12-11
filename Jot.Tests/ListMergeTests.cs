namespace Jot.Tests;

public class ListMergeTests
{
    // Bringing a list up to date without starting it again.
    [Fact]
    public void Bringing_a_list_up_to_date()
    {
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
    }
}
