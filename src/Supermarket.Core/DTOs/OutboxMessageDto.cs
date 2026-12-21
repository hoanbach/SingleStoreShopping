using Supermarket.Core.Enums;

namespace Supermarket.Core.DTOs;

/// <summary>
/// Dữ liệu một bản ghi Outbox đọc ra từ dbo.OutboxMessages để dispatcher publish.
/// </summary>
public sealed record OutboxMessageDto(
    long OutboxMessageId,
    Guid EventId,
    string EventType,
    int SchemaVersion,
    string AggregateType,
    int AggregateId,
    string Topic,
    string Payload,
    OutboxMessageStatus Status,
    DateTime OccurredAtUtc,
    DateTime CreatedAtUtc,
    DateTime? PublishedAtUtc,
    int AttemptCount,
    DateTime NextAttemptAtUtc,
    Guid? LockToken,
    DateTime? LockedUntilUtc,
    string? LastError);
