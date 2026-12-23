using System.Text.RegularExpressions;
using Avalonia.Controls;
using Jot.App.Support.Styles;

namespace Jot.App.Sections.Project;

/// <summary>Searching Google, in the default browser, for the words selected in the text or in the formatted note.</summary>
public partial class ProjectView
{
    private const int MaxSearchLength = 300;
    private const int MaxLabelLength = 30;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>The menu entry that searches for the selected words, or null when nothing is selected.</summary>
    private MenuItem? SearchItem(string selected)
    {
        var words = Whitespace().Replace(selected, " ").Trim();
        if (words.Length == 0)
            return null;

        if (words.Length > MaxSearchLength)
            words = words[..MaxSearchLength];

        var shown = words.Length > MaxLabelLength ? words[..MaxLabelLength].TrimEnd() + "…" : words;
        var item = new MenuItem { Header = $"Search Google for “{shown}”" }.WithIcon(JotIcons.Globe);
        item.Click += (_, _) => OpenInBrowser(new Uri("https://www.google.com/search?q=" + Uri.EscapeDataString(words)));
        return item;
    }
}
