using System.Collections.ObjectModel;

namespace Jot.Services.Projects;

/// <summary>
/// Brings a list that is on screen into line with a fresh reading of what it shows, changing only what differs. What is
/// still there stays the same object, so a tree keeps what is open, selected and scrolled to.
/// </summary>
public static class ListMerge
{
    /// <param name="items">The list on screen, changed in place.</param>
    /// <param name="wanted">What it should show, in order.</param>
    /// <param name="keyOf">Tells an item apart from the others. Equal to <paramref name="wantedKeyOf"/> for the same thing.</param>
    /// <param name="create">Makes the item for something new.</param>
    /// <param name="update">Takes on whatever has changed about something that was already there.</param>
    /// <param name="keepStill">
    /// True for an item that must not be moved, such as the selected one: when the order changes the others go round it.
    /// No more than one item should be.
    /// </param>
    public static void Apply<TItem, TWanted>(
        ObservableCollection<TItem> items,
        IReadOnlyList<TWanted> wanted,
        Func<TItem, string> keyOf,
        Func<TWanted, string> wantedKeyOf,
        Func<TWanted, TItem> create,
        Action<TItem, TWanted> update,
        Func<TItem, bool>? keepStill = null)
        where TItem : class
    {
        var keys = wanted.Select(wantedKeyOf).ToHashSet(StringComparer.Ordinal);
        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (!keys.Contains(keyOf(items[i])))
                items.RemoveAt(i);
        }

        var existing = items.ToDictionary(keyOf, StringComparer.Ordinal);
        var target = new List<TItem>(wanted.Count);
        foreach (var entry in wanted)
        {
            if (existing.TryGetValue(wantedKeyOf(entry), out var item))
                update(item, entry);
            else
                item = create(entry);

            target.Add(item);
        }

        for (var i = 0; i < target.Count; i++)
        {
            while (i >= items.Count || !ReferenceEquals(items[i], target[i]))
            {
                var from = items.IndexOf(target[i]);
                if (from < 0)
                    items.Insert(i, target[i]);
                else if (keepStill?.Invoke(target[i]) == true)
                    items.Move(i, from);   // what is in its way goes past it
                else
                    items.Move(from, i);
            }
        }
    }
}
