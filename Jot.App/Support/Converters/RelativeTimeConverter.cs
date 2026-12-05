using System.Globalization;
using Avalonia.Data.Converters;

namespace Jot.App.Support.Converters;

/// <summary>
/// Turns a local time into "today", "yesterday", "3 days ago" or a date, prefixed by the parameter
/// when there is one ("Modified 3 days ago").
/// </summary>
public class RelativeTimeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DateTime when)
            return null;

        var days = (DateTime.Today - when.Date).Days;
        var text = days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => $"{days} days ago",
            _ when when.Year == DateTime.Today.Year => when.ToString("MMM d", culture),
            _ => when.ToString("MMM d, yyyy", culture)
        };

        return parameter is string prefix && prefix.Length > 0 ? $"{prefix} {text}" : text;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
