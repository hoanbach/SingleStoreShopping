using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Supermarket.WPF.Views.Admin;

// Chỉ định dạng hiển thị ở ADM-02; giá nhập chưa biết không được biến thành 0đ.
public sealed class ProductPriceConverter : IValueConverter
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is decimal price ? $"{price.ToString("N0", Vietnamese)}đ" : "—";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
