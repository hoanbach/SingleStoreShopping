using Supermarket.Core.Enums;

namespace Supermarket.Core.Events;

/// <summary>
/// Payload sự kiện OrderCreated (không chứa PII khách hàng hay thông tin thanh toán).
/// </summary>
public sealed record OrderCreatedEvent(
    int OrderId,
    string Status,
    decimal TotalAmount,
    int ItemCount,
    DateTime OccurredAtUtc)
{
    public void Validate()
    {
        if (OrderId <= 0)
            throw new ArgumentOutOfRangeException(nameof(OrderId), "OrderId phải lớn hơn 0.");
        // Nghiệp vụ checkout hiện tại luôn khởi tạo đơn ở trạng thái Pending.
        if (!string.Equals(Status, nameof(OrderStatus.Pending), StringComparison.Ordinal))
            throw new ArgumentException("OrderCreatedEvent chỉ chấp nhận Status = Pending.", nameof(Status));
        if (TotalAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(TotalAmount), "TotalAmount không được âm.");
        if (ItemCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(ItemCount), "ItemCount phải lớn hơn 0.");
        if (OccurredAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("OccurredAtUtc phải ở múi giờ UTC.", nameof(OccurredAtUtc));
    }

    internal static bool IsValidOrderStatus(string? status) =>
        status is nameof(OrderStatus.Pending) or nameof(OrderStatus.Confirmed) or nameof(OrderStatus.Completed);
}
