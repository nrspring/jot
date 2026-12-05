using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace NRS.Mvvm.Converters;

public class BothLatLongConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null)
        {
            return false;
        }

        var type = value.GetType();
        var latProperty = type.GetProperty("Latitude");
        var longProperty = type.GetProperty("Longitude");

        if (latProperty is null || longProperty is null)
        {
            return false;
        }

        var latValue = latProperty.GetValue(value);
        var longValue = longProperty.GetValue(value);

        // Check if both have values (handles nullable doubles)
        if (latValue is double && longValue is double)
        {
            return true;
        }

        return false;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
