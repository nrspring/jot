using Avalonia.Controls;
using Avalonia.Media;

namespace Jot.App.Support.Styles;

/// <summary>For menus built in code. How they are drawn is in JotStyles.axaml.</summary>
public static class MenuItemLooks
{
    public static MenuItem WithIcon(this MenuItem item, Geometry icon)
    {
        item.Icon = new PathIcon { Data = icon };
        return item;
    }

    /// <summary>For a choice that takes something away: drawn in red.</summary>
    public static MenuItem AsDanger(this MenuItem item)
    {
        item.Classes.Add("danger");
        return item;
    }
}
