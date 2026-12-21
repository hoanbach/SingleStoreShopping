using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace Supermarket.WPF.Images;

// Binding chỉ tra ảnh đã chuẩn bị; tuyệt đối không giải mã ảnh trong Convert trên UI thread.
public sealed class ShoppingImageConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [int productId, IReadOnlyDictionary<int, BitmapSource?> images] &&
        images.TryGetValue(productId, out var image) ? image : null;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
