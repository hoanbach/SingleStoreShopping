namespace Supermarket.WPF.Navigation;

/// <summary>
/// Trừu tượng hóa việc chuyển callback từ luồng nền (MQTT) sang WPF UI thread an toàn.
/// </summary>
public interface IUiDispatcher
{
    bool IsShutdown { get; }

    /// <summary>
    /// Thực thi action trên UI thread; bỏ qua an toàn nếu UI dispatcher đã tắt hoặc đang shutdown.
    /// </summary>
    void InvokeAsync(Action action);
}
