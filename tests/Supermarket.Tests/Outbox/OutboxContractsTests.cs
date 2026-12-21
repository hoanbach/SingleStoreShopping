using System.Text.Json;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;

namespace Supermarket.Tests.Outbox;

public sealed class OutboxContractsTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void OrderCreatedEnvelopeRoundTripsJsonWithoutPii()
    {
        var eventId = Guid.NewGuid();
        var payload = new OrderCreatedEvent(42, nameof(OrderStatus.Pending), 125000.50m, 3, SampleUtc);
        var envelope = IntegrationEventEnvelope.CreateOrderCreated(payload, eventId);

        var json = OutboxJsonSerializer.Serialize(envelope);

        using (var doc = JsonDocument.Parse(json))
        {
            var data = doc.RootElement.GetProperty("data");
            var dataProps = data.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
            Xunit.Assert.Equal(new[] { "itemCount", "occurredAtUtc", "orderId", "status", "totalAmount" }, dataProps);
        }

        // Bảo đảm payload không chứa PII hoặc thông tin nhạy cảm.
        var lowerJson = json.ToLowerInvariant();
        foreach (var forbidden in new[] { "customeruserid", "customername", "fullname", "email", "phone", "address", "password", "paymentcredentials" })
        {
            Xunit.Assert.DoesNotContain(forbidden, lowerJson);
        }

        var restored = OutboxJsonSerializer.Deserialize(json);
        Xunit.Assert.Equal(eventId, restored.EventId);
        Xunit.Assert.Equal(IntegrationEventEnvelope.OrderCreatedEventType, restored.EventType);
        Xunit.Assert.Equal(1, restored.SchemaVersion);
        Xunit.Assert.Equal(SampleUtc, restored.OccurredAtUtc);
        Xunit.Assert.Equal(DateTimeKind.Utc, restored.OccurredAtUtc.Kind);
        Xunit.Assert.Equal(IntegrationEventEnvelope.OrderAggregateType, restored.AggregateType);
        Xunit.Assert.Equal(42, restored.AggregateId);
        Xunit.Assert.Equal(payload, restored.Data);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void OrderStatusChangedEnvelopeRoundTripsJsonAndPreservesEventId()
    {
        var eventId = Guid.NewGuid();
        var payload = new OrderStatusChangedEvent(
            77,
            nameof(OrderStatus.Pending),
            nameof(OrderStatus.Confirmed),
            SampleUtc);
        var envelope = IntegrationEventEnvelope.CreateOrderStatusChanged(payload, eventId);

        var firstJson = OutboxJsonSerializer.Serialize(envelope);
        var secondJson = OutboxJsonSerializer.Serialize(envelope);

        // EventId phải ổn định tuyệt đối qua các lần serialize/retry.
        Xunit.Assert.Equal(firstJson, secondJson);
        var restored = OutboxJsonSerializer.Deserialize(firstJson);
        Xunit.Assert.Equal(eventId, restored.EventId);
        Xunit.Assert.Equal(payload, restored.Data);
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("Pending", "Completed")]
    [Xunit.InlineData("Confirmed", "Pending")]
    [Xunit.InlineData("Completed", "Confirmed")]
    [Xunit.InlineData("Pending", "Pending")]
    [Xunit.InlineData("Unknown", "Confirmed")]
    public void OrderStatusChangedRejectsNonSequentialTransitions(string previous, string next)
    {
        var payload = new OrderStatusChangedEvent(10, previous, next, SampleUtc);
        Xunit.Assert.Throws<ArgumentException>(() => payload.Validate());
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void OrderCreatedRejectsInvalidValuesAndNonUtcTimestamp()
    {
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new OrderCreatedEvent(0, nameof(OrderStatus.Pending), 100m, 1, SampleUtc).Validate());
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new OrderCreatedEvent(1, nameof(OrderStatus.Pending), -1m, 1, SampleUtc).Validate());
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new OrderCreatedEvent(1, nameof(OrderStatus.Pending), 100m, 0, SampleUtc).Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new OrderCreatedEvent(1, nameof(OrderStatus.Pending), 100m, 1, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Local)).Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new OrderCreatedEvent(1, nameof(OrderStatus.Confirmed), 100m, 1, SampleUtc).Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new OrderCreatedEvent(1, nameof(OrderStatus.Completed), 100m, 1, SampleUtc).Validate());

        // Biên hợp lệ TotalAmount = 0 và Status = Pending.
        new OrderCreatedEvent(1, nameof(OrderStatus.Pending), 0m, 1, SampleUtc).Validate();
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void OrderStatusChangedAcceptsConfirmedToCompletedTransition()
    {
        var eventId = Guid.NewGuid();
        var payload = new OrderStatusChangedEvent(88, nameof(OrderStatus.Confirmed), nameof(OrderStatus.Completed), SampleUtc);
        var envelope = IntegrationEventEnvelope.CreateOrderStatusChanged(payload, eventId);

        var json = OutboxJsonSerializer.Serialize(envelope);
        var restored = OutboxJsonSerializer.Deserialize(json);
        Xunit.Assert.Equal(eventId, restored.EventId);
        Xunit.Assert.Equal(payload, restored.Data);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void RetryPolicyRejectsInvalidConfigurationAndLocalTime()
    {
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => new OutboxRetryPolicy(baseDelay: TimeSpan.Zero));
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => new OutboxRetryPolicy(baseDelay: TimeSpan.FromSeconds(-1)));
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new OutboxRetryPolicy(baseDelay: TimeSpan.FromSeconds(10), maxDelay: TimeSpan.FromSeconds(5)));
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => new OutboxRetryPolicy(jitterRatio: -0.1d));
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => new OutboxRetryPolicy(jitterRatio: 1.1d));

        var policy = new OutboxRetryPolicy();
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => policy.ComputeDelay(0));
        Xunit.Assert.Throws<ArgumentException>(() =>
            policy.ComputeNextAttemptAtUtc(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Local), 1));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void EnvelopeRejectsEmptyEventIdMismatchedAggregateOrUnsupportedVersion()
    {
        var created = new OrderCreatedEvent(5, nameof(OrderStatus.Pending), 50000m, 1, SampleUtc);

        Xunit.Assert.Throws<ArgumentException>(() =>
            IntegrationEventEnvelope.CreateOrderCreated(created, Guid.Empty));
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new IntegrationEventEnvelope(Guid.NewGuid(), "OrderCreated", 2, SampleUtc, "Order", 5, created).Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new IntegrationEventEnvelope(Guid.NewGuid(), "OrderCreated", 1, SampleUtc, "Order", 6, created).Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new IntegrationEventEnvelope(Guid.NewGuid(), "ProductUpdated", 1, SampleUtc, "Order", 5, created).Validate());
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void DeserializerRejectsMalformedMissingOrNonUtcJson()
    {
        Xunit.Assert.Throws<ArgumentException>(() => OutboxJsonSerializer.Deserialize(""));
        Xunit.Assert.ThrowsAny<JsonException>(() => OutboxJsonSerializer.Deserialize("{not-json}"));
        Xunit.Assert.Throws<JsonException>(() => OutboxJsonSerializer.Deserialize("{}"));

        // Thiếu hậu tố Z nên không phải DateTimeKind.Utc.
        var nonUtcJson = """
            {
              "eventId": "11111111-1111-1111-1111-111111111111",
              "eventType": "OrderCreated",
              "schemaVersion": 1,
              "occurredAtUtc": "2026-12-20T09:30:00",
              "aggregateType": "Order",
              "aggregateId": 1,
              "data": {
                "orderId": 1,
                "status": "Pending",
                "totalAmount": 100,
                "itemCount": 1,
                "occurredAtUtc": "2026-12-20T09:30:00"
              }
            }
            """;
        Xunit.Assert.Throws<ArgumentException>(() => OutboxJsonSerializer.Deserialize(nonUtcJson));
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("development")]
    [Xunit.InlineData("staging")]
    [Xunit.InlineData("production")]
    [Xunit.InlineData("qa-01")]
    public void TopicsFollowAdminOnlyConventionWithConfiguredEnvironment(string environment)
    {
        var createdTopic = OrderEventTopics.BuildOrderCreatedTopic(environment);
        var statusTopic = OrderEventTopics.BuildOrderStatusChangedTopic(environment);

        Xunit.Assert.Equal($"singlestore/{environment}/v1/admin/orders/events/created", createdTopic);
        Xunit.Assert.Equal($"singlestore/{environment}/v1/admin/orders/events/status-changed", statusTopic);
        Xunit.Assert.Equal(createdTopic, OrderEventTopics.ResolveTopic(environment, IntegrationEventEnvelope.OrderCreatedEventType));
        Xunit.Assert.Equal(statusTopic, OrderEventTopics.ResolveTopic(environment, IntegrationEventEnvelope.OrderStatusChangedEventType));
        Xunit.Assert.True(OrderEventTopics.IsAllowedAdminTopic(createdTopic, environment));
        Xunit.Assert.True(OrderEventTopics.IsAllowedAdminTopic(statusTopic, environment));
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("")]
    [Xunit.InlineData("   ")]
    [Xunit.InlineData("Dev")]
    [Xunit.InlineData("dev_local")]
    [Xunit.InlineData("dev/prod")]
    [Xunit.InlineData("dev+1")]
    [Xunit.InlineData("dev#")]
    [Xunit.InlineData("environment-name-exceeding-32-characters-long")]
    public void TopicValidationRejectsInvalidEnvironment(string environment)
    {
        Xunit.Assert.Throws<ArgumentException>(() => OrderEventTopics.ValidateEnvironment(environment));
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("singlestore/development/v1/admin/orders/events/+")]
    [Xunit.InlineData("singlestore/development/v1/admin/orders/#")]
    [Xunit.InlineData("singlestore/development/v1/customer/42/orders/events/created")]
    [Xunit.InlineData("singlestore/production/v1/admin/orders/events/created")]
    public void TopicAllowListRejectsWildcardsCustomerTopicsAndWrongEnvironment(string topic)
    {
        Xunit.Assert.False(OrderEventTopics.IsAllowedAdminTopic(topic, "development"));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void RetryPolicyComputesExponentialBackoffWithJitterAndMaxDelayCap()
    {
        var policy = new OutboxRetryPolicy(
            baseDelay: TimeSpan.FromSeconds(2),
            maxDelay: TimeSpan.FromSeconds(30),
            jitterRatio: 0.2d);

        // randomUnitDouble = 0.5 -> multiplier = 1.0 (không lệch jitter).
        Xunit.Assert.Equal(TimeSpan.FromSeconds(2), policy.ComputeDelay(1, () => 0.5d));
        Xunit.Assert.Equal(TimeSpan.FromSeconds(4), policy.ComputeDelay(2, () => 0.5d));
        Xunit.Assert.Equal(TimeSpan.FromSeconds(8), policy.ComputeDelay(3, () => 0.5d));
        Xunit.Assert.Equal(TimeSpan.FromSeconds(16), policy.ComputeDelay(4, () => 0.5d));
        // Bị chặn ở MaxDelay = 30s ngay cả khi attempt rất lớn (không tự ép DeadLetter).
        Xunit.Assert.Equal(TimeSpan.FromSeconds(30), policy.ComputeDelay(5, () => 0.5d));
        Xunit.Assert.Equal(TimeSpan.FromSeconds(30), policy.ComputeDelay(100, () => 0.5d));

        // Kiểm tra biên jitter [0.0 -> -20%, 1.0 -> +20%] tại attempt 2 (4s).
        Xunit.Assert.Equal(TimeSpan.FromMilliseconds(3200), policy.ComputeDelay(2, () => 0.0d));
        Xunit.Assert.Equal(TimeSpan.FromMilliseconds(4800), policy.ComputeDelay(2, () => 1.0d));

        var nextUtc = policy.ComputeNextAttemptAtUtc(SampleUtc, 2, () => 0.5d);
        Xunit.Assert.Equal(SampleUtc.AddSeconds(4), nextUtc);
        Xunit.Assert.Equal(DateTimeKind.Utc, nextUtc.Kind);
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData(OutboxMessageStatus.Pending, OutboxMessageStatus.Processing, true)]
    [Xunit.InlineData(OutboxMessageStatus.Processing, OutboxMessageStatus.Processing, true)]
    [Xunit.InlineData(OutboxMessageStatus.Processing, OutboxMessageStatus.Published, true)]
    [Xunit.InlineData(OutboxMessageStatus.Processing, OutboxMessageStatus.Pending, true)]
    [Xunit.InlineData(OutboxMessageStatus.Processing, OutboxMessageStatus.DeadLetter, true)]
    [Xunit.InlineData(OutboxMessageStatus.Pending, OutboxMessageStatus.Published, false)]
    [Xunit.InlineData(OutboxMessageStatus.Pending, OutboxMessageStatus.DeadLetter, false)]
    [Xunit.InlineData(OutboxMessageStatus.Published, OutboxMessageStatus.Pending, false)]
    [Xunit.InlineData(OutboxMessageStatus.Published, OutboxMessageStatus.Processing, false)]
    [Xunit.InlineData(OutboxMessageStatus.DeadLetter, OutboxMessageStatus.Pending, false)]
    [Xunit.InlineData(OutboxMessageStatus.DeadLetter, OutboxMessageStatus.Processing, false)]
    public void StatusTransitionMatrixMatchesOutboxStateMachine(
        OutboxMessageStatus current, OutboxMessageStatus next, bool expected)
    {
        Xunit.Assert.Equal(expected, OutboxRetryPolicy.CanTransition(current, next));
    }
}
