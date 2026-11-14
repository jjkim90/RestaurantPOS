using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace RestaurantPOS.WPF.Converters
{
    /// <summary>Collapses an element when the bound value is null (e.g. an optional cancel date).</summary>
    public class NullToCollapsedConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is null ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
