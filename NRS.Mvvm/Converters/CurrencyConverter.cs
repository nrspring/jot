using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace NRS.Mvvm.Converters;

public class CurrencyConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is decimal amount)
        {
            // Format the decimal as a currency string
            return string.Format(culture, "{0:F2}", amount);
        }

        return value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string input)
        {
            // Try to parse the input string back into a decimal, ignoring currency symbols and commas
            if (decimal.TryParse(input, System.Globalization.NumberStyles.Currency, culture, out decimal result))
            {
                return result;
            }
        }

        return 0; // Return this to indicate a conversion error
    }
}
