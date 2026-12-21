using System.Globalization;
using System.Windows.Data;

namespace Supermarket.WPF.Views.Customer;

public sealed class ShoppingCardWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width || !double.IsFinite(width) || width <= 0) return 350d;
        var columns = Math.Clamp((int)(width / 310), 1, 3);
        // Chừa margin phải 12 DIP, không kéo card đơn vượt 350 DIP.
        return Math.Max(1, Math.Min(350, Math.Floor(width / columns) - 12));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
