namespace Supermarket.Core.Events;

/// <summary>
/// Envelope thống nhất cho mọi integration event lưu trong Outbox và gửi qua MQTT.
/// </summary>
public sealed record IntegrationEventEnvelope(
    Guid EventId,
    string EventType,
    int SchemaVersion,
    DateTime OccurredAtUtc,
    string AggregateType,
    int AggregateId,
    object Data)
{
    public const string OrderAggregateType = "Order";
    public const string OrderCreatedEventType = "OrderCreated";
    public const string OrderStatusChangedEventType = "OrderStatusChanged";
    public const int CurrentSchemaVersion = 1;

    /// <summary>
    /// Tạo envelope OrderCreated với EventId tạo một lần và giữ ổn định qua các lần retry.
    /// </summary>
    public static IntegrationEventEnvelope CreateOrderCreated(OrderCreatedEvent payload, Guid? eventId = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var envelope = new IntegrationEventEnvelope(
            eventId ?? Guid.NewGuid(),
            OrderCreatedEventType,
            CurrentSchemaVersion,
            payload.OccurredAtUtc,
            OrderAggregateType,
            payload.OrderId,
            payload);
        envelope.Validate();
        return envelope;
    }

    /// <summary>
    /// Tạo envelope OrderStatusChanged với EventId tạo một lần và giữ ổn định qua các lần retry.
    /// </summary>
    public static IntegrationEventEnvelope CreateOrderStatusChanged(OrderStatusChangedEvent payload, Guid? eventId = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var envelope = new IntegrationEventEnvelope(
            eventId ?? Guid.NewGuid(),
            OrderStatusChangedEventType,
            CurrentSchemaVersion,
            payload.OccurredAtUtc,
            OrderAggregateType,
            payload.OrderId,
            payload);
        envelope.Validate();
        return envelope;
    }

    public void Validate()
    {
        if (EventId == Guid.Empty)
            throw new ArgumentException("EventId không được là Guid.Empty.", nameof(EventId));
        if (SchemaVersion != CurrentSchemaVersion)
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion), $"SchemaVersion hiện chỉ hỗ trợ phiên bản {CurrentSchemaVersion}.");
        if (OccurredAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("OccurredAtUtc phải ở múi giờ UTC.", nameof(OccurredAtUtc));
        if (!string.Equals(AggregateType, OrderAggregateType, StringComparison.Ordinal))
            throw new ArgumentException("AggregateType phải là 'Order'.", nameof(AggregateType));
        if (AggregateId <= 0)
            throw new ArgumentOutOfRangeException(nameof(AggregateId), "AggregateId phải lớn hơn 0.");
        if (Data is null)
            throw new ArgumentNullException(nameof(Data), "Payload Data không được null.");

        switch (EventType)
        {
            case OrderCreatedEventType:
                if (Data is not OrderCreatedEvent created)
                    throw new ArgumentException("Data của OrderCreated phải là OrderCreatedEvent.", nameof(Data));
                created.Validate();
                if (created.OrderId != AggregateId)
                    throw new ArgumentException("AggregateId phải trùng với OrderCreatedEvent.OrderId.", nameof(AggregateId));
                if (created.OccurredAtUtc != OccurredAtUtc)
                    throw new ArgumentException("OccurredAtUtc của envelope phải khớp với payload.", nameof(OccurredAtUtc));
                break;

            case OrderStatusChangedEventType:
                if (Data is not OrderStatusChangedEvent changed)
                    throw new ArgumentException("Data của OrderStatusChanged phải là OrderStatusChangedEvent.", nameof(Data));
                changed.Validate();
                if (changed.OrderId != AggregateId)
                    throw new ArgumentException("AggregateId phải trùng với OrderStatusChangedEvent.OrderId.", nameof(AggregateId));
                if (changed.OccurredAtUtc != OccurredAtUtc)
                    throw new ArgumentException("OccurredAtUtc của envelope phải khớp với payload.", nameof(OccurredAtUtc));
                break;

            default:
                throw new ArgumentException($"EventType '{EventType}' không thuộc phạm vi M11.", nameof(EventType));
        }
    }
}
