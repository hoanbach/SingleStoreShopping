using System.Windows;
using System.Windows.Controls;

namespace Supermarket.WPF.Views.Customer;

public partial class OrderHistoryView : UserControl
{
    private bool _compact;

    public OrderHistoryView() => InitializeComponent();

    private void HistoryLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Khi hẹp, giữ đủ cột và nút xem chi tiết bằng cách chuyển tóm tắt xuống dưới bảng.
        var compact = e.NewSize.Width < 820;
        if (TrackingPanel is null || compact == _compact) return;
        _compact = compact;
        TrackingGap.Width = new GridLength(compact ? 0 : 16);
        TrackingColumn.MinWidth = compact ? 0 : 224;
        TrackingColumn.Width = compact ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(TrackingPanel, compact ? 1 : 0);
        Grid.SetColumn(TrackingPanel, compact ? 0 : 2);
        TrackingPanel.Margin = new Thickness(0, compact ? 12 : 0, 0, 0);
        FullTracking.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactTracking.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
    }
}
