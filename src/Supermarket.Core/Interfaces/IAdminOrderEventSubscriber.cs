using Supermarket.Core.Events;

namespace Supermarket.Core.Interfaces;

/// <summary>
/// Hợp đồng MQTT Subscriber chỉ dành cho phiên Admin, nhận thông báo OrderCreated và OrderStatusChanged.
/// Không ghi SQL và không thay thế SQL Server làm nguồn sự thật.
/// </summary>
public interface IAdminOrderEventSubscriber
{
    bool IsRunning { get; }
    bool IsConnected { get; }

    /// <summary>
    /// Phát ra trên background thread sau khi event đã vượt qua validate và deduplication.
    /// </summary>
    event Action<IntegrationEventEnvelope>? EventReceived;

    /// <summary>
    /// Phát ra sau khi subscriber kết nối lại và subscribe lại thành công để Admin reload SQL.
    /// </summary>
    event Action? Reconnected;

    void Start();
    Task StopAsync(CancellationToken cancellationToken = default);
}
