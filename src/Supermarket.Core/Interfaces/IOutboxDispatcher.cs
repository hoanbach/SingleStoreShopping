namespace Supermarket.Core.Interfaces;

/// <summary>
/// Hợp đồng điều phối vòng đời Outbox Dispatcher trong tiến trình WPF Admin.
/// </summary>
public interface IOutboxDispatcher
{
    bool IsRunning { get; }

    /// <summary>
    /// Khởi chạy vòng lặp nền không chặn UI thread (an toàn khi gọi lặp).
    /// </summary>
    void Start();

    /// <summary>
    /// Dừng vòng lặp nền và ngắt kết nối publisher an toàn.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Thực thi đúng một chu kỳ claim và publish để hỗ trợ kiểm thử deterministic.
    /// </summary>
    Task<int> RunOnceAsync(CancellationToken cancellationToken = default);
}
