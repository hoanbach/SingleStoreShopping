using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Supermarket.WPF.Images;

public sealed class StoredImageConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is byte[] data ? ProductImageProcessor.TryCreatePreview(data) ?? DependencyProperty.UnsetValue
                             : DependencyProperty.UnsetValue;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
