using System.Globalization;
using Avalonia.Data.Converters;
using Jot.App.Support.Constants;
using Jot.App.Support.Styles;

namespace Jot.App.Support.Converters;

/// <summary>Picks the sidebar icon for a page from its name, so the shared page catalog needs no icon of its own.</summary>
public class SectionIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        SectionConstants.HOME => JotIcons.Projects,
        SectionConstants.PROJECT => JotIcons.FolderOpen,
        SectionConstants.ADMINISTRATION => JotIcons.Settings,
        _ => JotIcons.File
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
