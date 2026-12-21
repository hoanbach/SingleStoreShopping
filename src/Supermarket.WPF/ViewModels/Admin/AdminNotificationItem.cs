using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Supermarket.WPF.ViewModels.Admin;

/// <summary>
/// Model hiển thị một thông báo sự kiện đơn hàng cho Admin (không chứa PII khách hàng).
/// </summary>
public sealed class AdminNotificationItem : ObservableObject
{
    private bool _isRead;

    public Guid EventId { get; }
    public int OrderId { get; }
    public string EventType { get; }
    public string Title { get; }
    public string Message { get; }
    public DateTime OccurredAtUtc { get; }
    public string TimeDisplay { get; }

    public bool IsRead
    {
        get => _isRead;
        set => SetProperty(ref _isRead, value);
    }

    public AdminNotificationItem(
        Guid eventId,
        int orderId,
        string eventType,
        string title,
        string message,
        DateTime occurredAtUtc)
    {
        EventId = eventId;
        OrderId = orderId;
        EventType = eventType;
        Title = title;
        Message = message;
        OccurredAtUtc = occurredAtUtc;
        TimeDisplay = occurredAtUtc.ToLocalTime().ToString("HH:mm:ss dd/MM", CultureInfo.InvariantCulture);
    }
}
