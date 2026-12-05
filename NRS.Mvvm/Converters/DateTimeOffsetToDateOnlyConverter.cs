using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace NRS.Mvvm.Converters;

public class DateTimeOffsetToDateOnlyConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            DateOnly valueCast => new DateTime(valueCast.Year, valueCast.Month, valueCast.Day),
            DateTime valueCastDt => new DateTime(valueCastDt.Year, valueCastDt.Month, valueCastDt.Day),
            _ => new DateTime(1900, 1, 1)
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is DateTime valueCast)
        {
            return DateOnly.FromDateTime(valueCast.Date);
        }

        return new DateOnly(1900, 1, 1);
    }
}
