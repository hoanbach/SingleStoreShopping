using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;

namespace Supermarket.WPF.Views.Customer;

public partial class ShoppingView : UserControl
{
    public ShoppingView() => InitializeComponent();

    // Border không tự clip con theo CornerRadius; dùng kích thước thực để bo cả ảnh lẫn lớp gradient.
    private void Banner_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ((Border)sender).Clip = new RectangleGeometry(new Rect(e.NewSize), 24, 24);
}
