using System.Globalization;
using System.Windows.Data;

namespace Supermarket.WPF.Views.Customer;

// Cùng quy tắc nhóm tên với ADM-D02; danh mục mới vẫn có icon thẻ mặc định, không cần field SQL.
public sealed class CategoryIconKindConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var name = (value as string)?.Trim().ToLowerInvariant() ?? string.Empty;
        if (name.Contains("rau")) return "Vegetable";
        if (name.Contains("trái cây") || name.Contains("hoa quả")) return "Fruit";
        if (name.Contains("sữa") || name.Contains("trứng")) return "Dairy";
        if (name.Contains("đồ uống") || name.Contains("nước")) return "Drink";
        if (name.Contains("đồ khô") || name.Contains("gia vị") || name.Contains("bánh") || name.Contains("mì")) return "Pantry";
        return "Other";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
