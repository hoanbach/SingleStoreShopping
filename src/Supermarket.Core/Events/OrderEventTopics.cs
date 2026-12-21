using System.Text.RegularExpressions;

namespace Supermarket.Core.Events;

/// <summary>
/// Quy ước và kiểm tra hợp lệ MQTT topic Admin-only theo cấu hình environment (không hardcode môi trường).
/// </summary>
public static partial class OrderEventTopics
{
    public const int MaxEnvironmentLength = 32;

    [GeneratedRegex("^[a-z0-9-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EnvironmentPattern();

    public static string ValidateEnvironment(string? environment)
    {
        if (string.IsNullOrWhiteSpace(environment))
            throw new ArgumentException("Thiếu cấu hình MQTT environment.", nameof(environment));
        if (environment.Length > MaxEnvironmentLength)
            throw new ArgumentException($"MQTT environment không được vượt quá {MaxEnvironmentLength} ký tự.", nameof(environment));
        if (!EnvironmentPattern().IsMatch(environment))
            throw new ArgumentException("MQTT environment chỉ cho phép ký tự [a-z0-9-].", nameof(environment));

        return environment;
    }

    public static string BuildOrderCreatedTopic(string environment)
    {
        var env = ValidateEnvironment(environment);
        return $"singlestore/{env}/v1/admin/orders/events/created";
    }

    public static string BuildOrderStatusChangedTopic(string environment)
    {
        var env = ValidateEnvironment(environment);
        return $"singlestore/{env}/v1/admin/orders/events/status-changed";
    }

    public static string ResolveTopic(string environment, string eventType) => eventType switch
    {
        IntegrationEventEnvelope.OrderCreatedEventType => BuildOrderCreatedTopic(environment),
        IntegrationEventEnvelope.OrderStatusChangedEventType => BuildOrderStatusChangedTopic(environment),
        _ => throw new ArgumentException($"EventType '{eventType}' không có topic hợp lệ.", nameof(eventType))
    };

    public static bool IsAllowedAdminTopic(string? topic, string environment)
    {
        if (string.IsNullOrWhiteSpace(topic))
            return false;
        // Chặn tuyệt đối wildcard MQTT (+, #) và mọi topic ngoài 2 topic Admin đã chốt.
        if (topic.Contains('+') || topic.Contains('#'))
            return false;

        return string.Equals(topic, BuildOrderCreatedTopic(environment), StringComparison.Ordinal) ||
               string.Equals(topic, BuildOrderStatusChangedTopic(environment), StringComparison.Ordinal);
    }
}
