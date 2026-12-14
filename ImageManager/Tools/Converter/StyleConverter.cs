using System.Windows;
using System.Windows.Data;

namespace ImageManager.Tools.Converter
{
    public class StyleConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {

            return value is string str ? Application.Current.FindResource(str) : null;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
