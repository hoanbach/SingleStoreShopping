using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Events;

namespace Supermarket.Infrastructure.Outbox;

/// <summary>
/// Ghi integration event vào dbo.OutboxMessages trong cùng SQL transaction với nghiệp vụ.
/// Không tự mở kết nối và không tự commit/rollback.
/// </summary>
public sealed class OutboxSqlWriter
{
    private const string InsertOutboxSql = """
        INSERT INTO dbo.OutboxMessages
        (
            EventId, EventType, SchemaVersion, AggregateType, AggregateId,
            Topic, Payload, Status, OccurredAtUtc, CreatedAtUtc,
            PublishedAtUtc, AttemptCount, NextAttemptAtUtc, LockToken, LockedUntilUtc, LastError
        )
        OUTPUT INSERTED.OutboxMessageId
        VALUES
        (
            @EventId, @EventType, @SchemaVersion, @AggregateType, @AggregateId,
            @Topic, @Payload, N'Pending', @OccurredAtUtc, @CreatedAtUtc,
            NULL, 0, @NextAttemptAtUtc, NULL, NULL, NULL
        );
        """;

    private readonly string _environment;
    private readonly Func<DateTime> _utcNow;

    public OutboxSqlWriter(string environment, Func<DateTime>? utcNow = null)
    {
        _environment = OrderEventTopics.ValidateEnvironment(environment);
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public async Task<long> WriteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IntegrationEventEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(envelope);

        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("OutboxSqlWriter yêu cầu SqlConnection đang mở từ nghiệp vụ.");
        if (!ReferenceEquals(transaction.Connection, connection))
            throw new ArgumentException("SqlTransaction không thuộc về SqlConnection đã truyền.", nameof(transaction));

        // Serialize và validate một lần duy nhất; giữ nguyên EventId của envelope.
        var payloadJson = OutboxJsonSerializer.Serialize(envelope);
        var topic = OrderEventTopics.ResolveTopic(_environment, envelope.EventType);
        var nowUtc = _utcNow();
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new InvalidOperationException("Thời điểm tạo bản ghi Outbox phải ở múi giờ UTC.");

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertOutboxSql;

        command.Parameters.Add("@EventId", SqlDbType.UniqueIdentifier).Value = envelope.EventId;
        command.Parameters.Add("@EventType", SqlDbType.NVarChar, 100).Value = envelope.EventType;
        command.Parameters.Add("@SchemaVersion", SqlDbType.Int).Value = envelope.SchemaVersion;
        command.Parameters.Add("@AggregateType", SqlDbType.NVarChar, 100).Value = envelope.AggregateType;
        command.Parameters.Add("@AggregateId", SqlDbType.Int).Value = envelope.AggregateId;
        command.Parameters.Add("@Topic", SqlDbType.NVarChar, 250).Value = topic;
        command.Parameters.Add("@Payload", SqlDbType.NVarChar, -1).Value = payloadJson;

        var occurredParam = command.Parameters.Add("@OccurredAtUtc", SqlDbType.DateTime2);
        occurredParam.Scale = 3;
        occurredParam.Value = envelope.OccurredAtUtc;

        var createdParam = command.Parameters.Add("@CreatedAtUtc", SqlDbType.DateTime2);
        createdParam.Scale = 3;
        createdParam.Value = nowUtc;

        var nextAttemptParam = command.Parameters.Add("@NextAttemptAtUtc", SqlDbType.DateTime2);
        nextAttemptParam.Scale = 3;
        nextAttemptParam.Value = nowUtc;

        var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return scalar is long id
            ? id
            : throw new InvalidOperationException("Không nhận được OutboxMessageId sau khi ghi dbo.OutboxMessages.");
    }
}
