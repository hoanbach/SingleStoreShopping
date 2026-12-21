namespace Supermarket.Core.Interfaces;

/// <summary>
/// Hợp đồng publish integration event JSON lên MQTT broker (QoS 1, Retain = false).
/// </summary>
public interface IMqttOrderPublisher
{
    /// <summary>
    /// Gửi nguyên chuỗi JSON envelope lên topic đã chỉ định và chỉ hoàn tất khi broker xác nhận (PUBACK).
    /// </summary>
    Task PublishAsync(string topic, string payloadJson, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ngắt kết nối MQTT an toàn khi dừng dispatcher hoặc thoát ứng dụng.
    /// </summary>
    Task DisconnectAsync(CancellationToken cancellationToken = default);
}
