using Avalonia.Data.Converters;
using NRS.Mvvm.Validation;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace NRS.Mvvm.Converters;

public class ValidationConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ObservableCollection<ValidationItemViewModel> items)
        {
            var found = items.FirstOrDefault(x => x.FieldName == parameter?.ToString());
            if (found is not null)
            {
                return found.Message;
            }
        }

        return string.Empty;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
