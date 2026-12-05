using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using NRS.Mvvm.DTO;
using NRS.Mvvm.Interfaces;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.Converters
{
    public class EntityCatalogDataRowConverter : IMultiValueConverter
    {
        public SolidColorBrush? ItemDeletedBrush { get; set; }
        public SolidColorBrush? ItemHasErrorsBrush { get; set; }
        public SolidColorBrush? ItemAddedBrush { get; set; }
        public SolidColorBrush? ItemHasChangesBrush { get; set; }

        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            var resources = Application.Current?.Resources;

            var hasErrors = values[0] as bool? ?? false;
            var hasChanges = values[1] as bool? ?? false;
            var isDeleted = values[2] as bool? ?? false;
            var isNew = values[3] as bool? ?? false;

            if (isDeleted)
            {
                return ItemDeletedBrush ?? new SolidColorBrush(Color.Parse("#FF8080"));
            }

            if (hasErrors)
            {
                return ItemHasErrorsBrush ?? new SolidColorBrush(Color.Parse("#FFB8B8"));
            }

            if (isNew)
            {
                return ItemAddedBrush ?? new SolidColorBrush(Color.Parse("#B8FFB8"));
            }

            if (hasChanges)
            {
                return ItemHasChangesBrush ?? new SolidColorBrush(Color.Parse("#FFFFB8"));
            }


            return new SolidColorBrush(Color.Parse("#00000000"));
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }

        private static bool TryGetBrush(IResourceDictionary? resources, string key, out IBrush? brush)
        {
            brush = null;
            if (resources == null) return false;
            if (resources.TryGetValue(key, out var value) && value is IBrush b)
            {
                brush = b;
                return true;
            }
            return false;
        }
    }
}