using Supermarket.Core.Enums;

namespace Supermarket.Core.Events;

/// <summary>
/// Payload sự kiện OrderStatusChanged (không chứa PII khách hàng).
/// </summary>
public sealed record OrderStatusChangedEvent(
    int OrderId,
    string PreviousStatus,
    string NewStatus,
    DateTime OccurredAtUtc)
{
    public void Validate()
    {
        if (OrderId <= 0)
            throw new ArgumentOutOfRangeException(nameof(OrderId), "OrderId phải lớn hơn 0.");
        if (!OrderCreatedEvent.IsValidOrderStatus(PreviousStatus))
            throw new ArgumentException("PreviousStatus không hợp lệ.", nameof(PreviousStatus));
        if (!OrderCreatedEvent.IsValidOrderStatus(NewStatus))
            throw new ArgumentException("NewStatus không hợp lệ.", nameof(NewStatus));

        // Chỉ cho phép chuyển trạng thái tuần tự theo nghiệp vụ Pending -> Confirmed -> Completed.
        var validTransition = (PreviousStatus, NewStatus) is
            (nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed)) or
            (nameof(OrderStatus.Confirmed), nameof(OrderStatus.Completed));
        if (!validTransition)
            throw new ArgumentException($"Chuyển trạng thái {PreviousStatus} -> {NewStatus} không hợp lệ.", nameof(NewStatus));

        if (OccurredAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("OccurredAtUtc phải ở múi giờ UTC.", nameof(OccurredAtUtc));
    }
}
