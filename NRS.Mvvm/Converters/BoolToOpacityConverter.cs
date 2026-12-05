using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace NRS.Mvvm.Converters;

public class BoolToOpacityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool boolValue ? (boolValue ? 0.25 : 1.0) : 1.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotImplementedException();
}
