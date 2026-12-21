using System.Windows;

namespace Supermarket.WPF.Navigation;

/// <summary>
/// Triển khai IUiDispatcher sử dụng Dispatcher của WPF Application, tránh lỗi khi app đang đóng.
/// </summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    public bool IsShutdown
    {
        get
        {
            var dispatcher = Application.Current?.Dispatcher;
            return dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished;
        }
    }

    public void InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return;

        if (dispatcher.CheckAccess())
        {
            action();
            return;
        }

        try
        {
            _ = dispatcher.BeginInvoke(action);
        }
        catch
        {
            // Bỏ qua nếu dispatcher vừa chuyển sang trạng thái shutdown ngay thời điểm gọi.
        }
    }
}
