using System.Text.Json;

namespace Supermarket.Core.Events;

/// <summary>
/// Serialize và deserialize IntegrationEventEnvelope một lần duy nhất để lưu Outbox và truyền nguyên vẹn qua MQTT.
/// </summary>
public static class OutboxJsonSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static string Serialize(IntegrationEventEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        envelope.Validate();
        return JsonSerializer.Serialize(envelope, SerializerOptions);
    }

    public static IntegrationEventEnvelope Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("JSON envelope không được rỗng.", nameof(json));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("JSON envelope phải là một đối tượng JSON.");

        var eventId = ReadRequiredProperty(root, "eventId").GetGuid();
        var eventType = ReadRequiredProperty(root, "eventType").GetString()
            ?? throw new JsonException("Thiếu eventType.");
        var schemaVersion = ReadRequiredProperty(root, "schemaVersion").GetInt32();
        var occurredAtUtc = ReadRequiredUtcDateTime(root, "occurredAtUtc");
        var aggregateType = ReadRequiredProperty(root, "aggregateType").GetString()
            ?? throw new JsonException("Thiếu aggregateType.");
        var aggregateId = ReadRequiredProperty(root, "aggregateId").GetInt32();
        var dataElement = ReadRequiredProperty(root, "data");
        if (dataElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Trường data phải là đối tượng JSON.");

        object data = eventType switch
        {
            IntegrationEventEnvelope.OrderCreatedEventType => DeserializeOrderCreated(dataElement),
            IntegrationEventEnvelope.OrderStatusChangedEventType => DeserializeOrderStatusChanged(dataElement),
            _ => throw new ArgumentException($"EventType '{eventType}' không được hỗ trợ.", nameof(json))
        };

        var envelope = new IntegrationEventEnvelope(
            eventId,
            eventType,
            schemaVersion,
            occurredAtUtc,
            aggregateType,
            aggregateId,
            data);
        envelope.Validate();
        return envelope;
    }

    private static OrderCreatedEvent DeserializeOrderCreated(JsonElement data)
    {
        var orderId = ReadRequiredProperty(data, "orderId").GetInt32();
        var status = ReadRequiredProperty(data, "status").GetString()
            ?? throw new JsonException("Thiếu status trong OrderCreatedEvent.");
        var totalAmount = ReadRequiredProperty(data, "totalAmount").GetDecimal();
        var itemCount = ReadRequiredProperty(data, "itemCount").GetInt32();
        var occurredAtUtc = ReadRequiredUtcDateTime(data, "occurredAtUtc");
        return new OrderCreatedEvent(orderId, status, totalAmount, itemCount, occurredAtUtc);
    }

    private static OrderStatusChangedEvent DeserializeOrderStatusChanged(JsonElement data)
    {
        var orderId = ReadRequiredProperty(data, "orderId").GetInt32();
        var previousStatus = ReadRequiredProperty(data, "previousStatus").GetString()
            ?? throw new JsonException("Thiếu previousStatus trong OrderStatusChangedEvent.");
        var newStatus = ReadRequiredProperty(data, "newStatus").GetString()
            ?? throw new JsonException("Thiếu newStatus trong OrderStatusChangedEvent.");
        var occurredAtUtc = ReadRequiredUtcDateTime(data, "occurredAtUtc");
        return new OrderStatusChangedEvent(orderId, previousStatus, newStatus, occurredAtUtc);
    }

    private static JsonElement ReadRequiredProperty(JsonElement element, string camelCaseName)
    {
        if (element.TryGetProperty(camelCaseName, out var exact))
            return exact;

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, camelCaseName, StringComparison.OrdinalIgnoreCase))
                return property.Value;
        }

        throw new JsonException($"Thiếu trường bắt buộc '{camelCaseName}'.");
    }

    private static DateTime ReadRequiredUtcDateTime(JsonElement element, string name)
    {
        var value = ReadRequiredProperty(element, name).GetDateTime();
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException($"Trường '{name}' phải mang thông tin múi giờ UTC.");
        return value;
    }
}
