using System;
using System.IO;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace NRS.Mvvm.Converters
{
    public class Base64ToBitmapConverter : IValueConverter
    {
        public int MaxWidth { get; set; } = 800;

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is string s && !string.IsNullOrWhiteSpace(s))
            {
                try
                {
                    // Support data URIs like "data:image/png;base64,...."
                    var comma = s.IndexOf(',');
                    if (comma >= 0 && s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        s = s.Substring(comma + 1);

                    var bytes = System.Convert.FromBase64String(s);
                    using (var ms = new MemoryStream(bytes, writable: false))
                    {
                        // Use DecodeToWidth for memory efficiency
                        return Bitmap.DecodeToWidth(ms, MaxWidth);
                    }
                }
                catch
                {
                    // fall through to return null on failure
                }
            }
            return null;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotImplementedException();
    }
}