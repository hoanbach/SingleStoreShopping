using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Outbox;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Outbox;

/// <summary>
/// Bộ SQL Integration Tests cho M11.1 (OutboxSqlWriter + OutboxRepository + ràng buộc dbo.OutboxMessages).
/// Chỉ chạy trên SingleStoreSupermarket_Test sau khi chủ dự án xác nhận DB và chạy 08_CreateOutboxMessages_Test.sql.
/// </summary>
[Xunit.Collection("OutboxSqlIntegration")]
public sealed class OutboxRepositoryIntegrationTests
{
    private const string TestEnvironment = "development";

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task WriteAsyncCommitsInsideTransactionAndRollsBackWhenTransactionRollsBackAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var nowUtc = TruncateToMs(DateTime.UtcNow);
        var writer = new OutboxSqlWriter(TestEnvironment, () => nowUtc);

        try
        {
            var committedEvent = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(900001, nameof(OrderStatus.Pending), 50000m, 2, nowUtc));
            var rolledBackEvent = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(900002, nameof(OrderStatus.Pending), 70000m, 1, nowUtc));

            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            {
                await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
                {
                    var id = await writer.WriteAsync(connection, tx, committedEvent, ct);
                    createdIds.Add(id);
                    await tx.CommitAsync(ct);
                }

                await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
                {
                    _ = await writer.WriteAsync(connection, tx, rolledBackEvent, ct);
                    await tx.RollbackAsync(ct);
                }

                Xunit.Assert.Equal(1, await CountByEventIdAsync(connection, committedEvent.EventId, ct));
                Xunit.Assert.Equal(0, await CountByEventIdAsync(connection, rolledBackEvent.EventId, ct));
            }
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task DatabaseEnforcesUniqueEventIdAndCheckConstraintsAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var nowUtc = TruncateToMs(DateTime.UtcNow);
        var writer = new OutboxSqlWriter(TestEnvironment, () => nowUtc);

        try
        {
            var duplicateId = Guid.NewGuid();
            var envelope = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(900003, nameof(OrderStatus.Pending), 10000m, 1, nowUtc), duplicateId);

            await using var connection = await OpenVerifiedTestConnectionAsync(factory, ct);
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                createdIds.Add(await writer.WriteAsync(connection, tx, envelope, ct));
                await tx.CommitAsync(ct);
            }

            // Vi phạm UQ_OutboxMessages_EventId.
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                await Xunit.Assert.ThrowsAsync<SqlException>(() => writer.WriteAsync(connection, tx, envelope, ct));
                await tx.RollbackAsync(ct);
            }

            // Vi phạm CHECK: Status, Payload không phải JSON, Published/Processing/Pending/DeadLetter lease, EventId, AttemptCount, SchemaVersion, AggregateId.
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "InvalidStatus", "{}", null, null, null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Pending", "not-json", null, null, null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Published", "{}", null, null, null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Published", "{}", nowUtc, Guid.NewGuid(), null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Processing", "{}", null, null, null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Pending", "{}", null, Guid.NewGuid(), nowUtc.AddMinutes(1), 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "DeadLetter", "{}", null, Guid.NewGuid(), nowUtc.AddMinutes(1), 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.Empty, "Pending", "{}", null, null, null, 0, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Pending", "{}", null, null, null, -1, ct));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Pending", "{}", null, null, null, 0, ct, schemaVersion: 0));
            await Xunit.Assert.ThrowsAsync<SqlException>(() => ExecuteRawInsertAsync(connection,
                Guid.NewGuid(), "Pending", "{}", null, null, null, 0, ct, aggregateId: 0));
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task ClaimPublishRetryDeadLetterLeaseExpiryAndLockTokenGuardWorkEndToEndAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var baseUtc = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var writer = new OutboxSqlWriter(TestEnvironment, () => baseUtc);
        var repository = new OutboxRepository(() => factory);

        try
        {
            var e1 = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(900010, nameof(OrderStatus.Pending), 20000m, 1, baseUtc));
            var e2 = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(900011, nameof(OrderStatus.Pending), 30000m, 2, baseUtc));

            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                createdIds.Add(await writer.WriteAsync(connection, tx, e1, ct));
                createdIds.Add(await writer.WriteAsync(connection, tx, e2, ct));
                await tx.CommitAsync(ct);
            }

            // 1. Claim batch -> cả 2 event khác aggregate đều được claim, AttemptCount = 1.
            var batch = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc, ct);
            var claimed1 = batch.Single(m => m.EventId == e1.EventId);
            var claimed2 = batch.Single(m => m.EventId == e2.EventId);
            Xunit.Assert.Equal(OutboxMessageStatus.Processing, claimed1.Status);
            Xunit.Assert.Equal(1, claimed1.AttemptCount);
            Xunit.Assert.NotNull(claimed1.LockToken);
            Xunit.Assert.Equal(baseUtc.AddSeconds(30), claimed1.LockedUntilUtc);

            // 2. LockToken sai phải bị từ chối.
            Xunit.Assert.False(await repository.MarkPublishedAsync(claimed1.OutboxMessageId, Guid.NewGuid(), baseUtc.AddSeconds(1), ct));
            Xunit.Assert.False(await repository.ScheduleRetryAsync(claimed1.OutboxMessageId, Guid.NewGuid(), baseUtc.AddSeconds(10), "err", ct));
            Xunit.Assert.False(await repository.MarkDeadLetterAsync(claimed1.OutboxMessageId, Guid.NewGuid(), "err", ct));

            // 3. MarkPublished với LockToken đúng -> thành công và không thể claim lại.
            Xunit.Assert.True(await repository.MarkPublishedAsync(claimed1.OutboxMessageId, claimed1.LockToken!.Value, baseUtc.AddSeconds(2), ct));
            Xunit.Assert.False(await repository.MarkPublishedAsync(claimed1.OutboxMessageId, claimed1.LockToken!.Value, baseUtc.AddSeconds(3), ct));

            // 4. Hết lease của e2 -> claim lại cấp LockToken mới, AttemptCount = 2; LockToken cũ bị vô hiệu.
            var reclaimedBatch = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(31), ct);
            var reclaimed2 = reclaimedBatch.Single(m => m.EventId == e2.EventId);
            Xunit.Assert.Equal(2, reclaimed2.AttemptCount);
            Xunit.Assert.NotEqual(claimed2.LockToken, reclaimed2.LockToken);
            Xunit.Assert.False(await repository.MarkPublishedAsync(reclaimed2.OutboxMessageId, claimed2.LockToken!.Value, baseUtc.AddSeconds(32), ct));

            // 5. ScheduleRetry -> chưa đến hạn không claim, đến hạn claim lại với AttemptCount = 3.
            var retryAt = baseUtc.AddSeconds(60);
            Xunit.Assert.True(await repository.ScheduleRetryAsync(reclaimed2.OutboxMessageId, reclaimed2.LockToken!.Value, retryAt, "Broker offline", ct));
            var beforeDue = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(50), ct);
            Xunit.Assert.DoesNotContain(beforeDue, m => m.EventId == e2.EventId);

            var atDue = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), retryAt, ct);
            var retried2 = atDue.Single(m => m.EventId == e2.EventId);
            Xunit.Assert.Equal(3, retried2.AttemptCount);
            Xunit.Assert.Equal(e2.EventId, retried2.EventId);

            // 6. MarkDeadLetter -> không bị claim lại.
            Xunit.Assert.True(await repository.MarkDeadLetterAsync(retried2.OutboxMessageId, retried2.LockToken!.Value, "Invalid payload", ct));
            var afterDeadLetter = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), retryAt.AddMinutes(5), ct);
            Xunit.Assert.DoesNotContain(afterDeadLetter, m => m.EventId == e2.EventId);
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task AggregateOrderingAndDeadLetterBlockSubsequentEventsOfSameAggregateAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var baseUtc = new DateTime(2026, 12, 20, 13, 0, 0, DateTimeKind.Utc);
        var writer = new OutboxSqlWriter(TestEnvironment, () => baseUtc);
        var repository = new OutboxRepository(() => factory);

        try
        {
            const int orderId = 900020;
            var created = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(orderId, nameof(OrderStatus.Pending), 50000m, 1, baseUtc));
            var confirmed = IntegrationEventEnvelope.CreateOrderStatusChanged(
                new OrderStatusChangedEvent(orderId, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), baseUtc.AddSeconds(1)));
            var completed = IntegrationEventEnvelope.CreateOrderStatusChanged(
                new OrderStatusChangedEvent(orderId, nameof(OrderStatus.Confirmed), nameof(OrderStatus.Completed), baseUtc.AddSeconds(2)));

            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                createdIds.Add(await writer.WriteAsync(connection, tx, created, ct));
                createdIds.Add(await writer.WriteAsync(connection, tx, confirmed, ct));
                createdIds.Add(await writer.WriteAsync(connection, tx, completed, ct));
                await tx.CommitAsync(ct);
            }

            // Chỉ event đầu tiên của orderId được claim; 2 event sau phải đợi.
            var step1 = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(5), ct);
            var claimedCreated = step1.Single(m => m.AggregateId == orderId);
            Xunit.Assert.Equal(created.EventId, claimedCreated.EventId);

            // Sau khi event 1 Published -> event 2 mới được claim.
            Xunit.Assert.True(await repository.MarkPublishedAsync(claimedCreated.OutboxMessageId, claimedCreated.LockToken!.Value, baseUtc.AddSeconds(6), ct));
            var step2 = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(7), ct);
            var claimedConfirmed = step2.Single(m => m.AggregateId == orderId);
            Xunit.Assert.Equal(confirmed.EventId, claimedConfirmed.EventId);

            // Nếu event 2 rơi vào DeadLetter -> event 3 (completed) PHẢI tiếp tục bị chặn.
            Xunit.Assert.True(await repository.MarkDeadLetterAsync(claimedConfirmed.OutboxMessageId, claimedConfirmed.LockToken!.Value, "Permanent error", ct));
            var step3 = await repository.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddMinutes(10), ct);
            Xunit.Assert.DoesNotContain(step3, m => m.AggregateId == orderId);
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task TwoConcurrentDispatchersClaimDisjointSetsWithoutOverlapAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var baseUtc = new DateTime(2026, 12, 20, 14, 0, 0, DateTimeKind.Utc);
        var writer = new OutboxSqlWriter(TestEnvironment, () => baseUtc);
        var dispatcherA = new OutboxRepository(() => factory);
        var dispatcherB = new OutboxRepository(() => factory);

        try
        {
            var eventIds = new HashSet<Guid>();
            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                for (var i = 0; i < 6; i++)
                {
                    var env = IntegrationEventEnvelope.CreateOrderCreated(
                        new OrderCreatedEvent(900100 + i, nameof(OrderStatus.Pending), 15000m, 1, baseUtc));
                    eventIds.Add(env.EventId);
                    createdIds.Add(await writer.WriteAsync(connection, tx, env, ct));
                }
                await tx.CommitAsync(ct);
            }

            var taskA = dispatcherA.ClaimBatchAsync(3, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(1), ct);
            var taskB = dispatcherB.ClaimBatchAsync(3, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(1), ct);
            var results = await Task.WhenAll(taskA, taskB);

            var claimedARows = results[0].Where(m => eventIds.Contains(m.EventId)).ToArray();
            var claimedBRows = results[1].Where(m => eventIds.Contains(m.EventId)).ToArray();
            var claimedA = claimedARows.Select(m => m.EventId).ToHashSet();
            var claimedB = claimedBRows.Select(m => m.EventId).ToHashSet();
            var claimedIdsA = claimedARows.Select(m => m.OutboxMessageId).ToHashSet();
            var claimedIdsB = claimedBRows.Select(m => m.OutboxMessageId).ToHashSet();

            // Hai dispatcher mỗi bên claim đúng 3 bản ghi, không trùng EventId hoặc OutboxMessageId và tổng đủ 6.
            Xunit.Assert.Equal(3, claimedA.Count);
            Xunit.Assert.Equal(3, claimedB.Count);
            Xunit.Assert.Empty(claimedA.Intersect(claimedB));
            Xunit.Assert.Empty(claimedIdsA.Intersect(claimedIdsB));
            Xunit.Assert.Equal(eventIds.Count, claimedA.Count + claimedB.Count);
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task OutboxSqlWriterRejectsClosedConnectionAndMismatchedTransactionAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var nowUtc = TruncateToMs(DateTime.UtcNow);
        var writer = new OutboxSqlWriter(TestEnvironment, () => nowUtc);
        var envelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(900201, nameof(OrderStatus.Pending), 12000m, 1, nowUtc));

        await using var connA = await OpenVerifiedTestConnectionAsync(factory, ct);
        await using var connB = await OpenVerifiedTestConnectionAsync(factory, ct);
        await using var txB = (SqlTransaction)await connB.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Transaction thuộc connB nhưng truyền connA phải bị từ chối.
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync(connA, txB, envelope, ct));

        // Connection đã đóng phải bị từ chối.
        await connA.CloseAsync();
        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => writer.WriteAsync(connA, txB, envelope, ct));

        await txB.RollbackAsync(ct);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task ClaimBatchRespectsBatchSizeAndSqlUtcClockAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var pastUtc = TruncateToMs(DateTime.UtcNow.AddMinutes(-2));
        var writer = new OutboxSqlWriter(TestEnvironment, () => pastUtc);
        var repository = new OutboxRepository(() => factory);

        try
        {
            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                for (var i = 0; i < 5; i++)
                {
                    var env = IntegrationEventEnvelope.CreateOrderCreated(
                        new OrderCreatedEvent(900300 + i, nameof(OrderStatus.Pending), 10000m, 1, pastUtc));
                    createdIds.Add(await writer.WriteAsync(connection, tx, env, ct));
                }
                await tx.CommitAsync(ct);
            }

            // Truyền utcNow = null để SQL Server dùng SYSUTCDATETIME() và giới hạn đúng batchSize = 2.
            var firstBatch = await repository.ClaimBatchAsync(2, TimeSpan.FromSeconds(30), utcNow: null, ct);
            Xunit.Assert.Equal(2, firstBatch.Count);

            foreach (var item in firstBatch)
            {
                Xunit.Assert.True(await repository.MarkPublishedAsync(item.OutboxMessageId, item.LockToken!.Value, publishedAtUtc: null, ct));
            }
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task TwoConcurrentDispatchersOnSameAggregatePreserveStrictOrderingAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var baseUtc = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);
        var writer = new OutboxSqlWriter(TestEnvironment, () => baseUtc);
        var dispatcherA = new OutboxRepository(() => factory);
        var dispatcherB = new OutboxRepository(() => factory);

        try
        {
            const int sharedOrderId = 900400;
            var e1 = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(sharedOrderId, nameof(OrderStatus.Pending), 25000m, 1, baseUtc));
            var e2 = IntegrationEventEnvelope.CreateOrderStatusChanged(
                new OrderStatusChangedEvent(sharedOrderId, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), baseUtc.AddSeconds(1)));
            var e3 = IntegrationEventEnvelope.CreateOrderStatusChanged(
                new OrderStatusChangedEvent(sharedOrderId, nameof(OrderStatus.Confirmed), nameof(OrderStatus.Completed), baseUtc.AddSeconds(2)));

            await using (var connection = await OpenVerifiedTestConnectionAsync(factory, ct))
            await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                createdIds.Add(await writer.WriteAsync(connection, tx, e1, ct));
                createdIds.Add(await writer.WriteAsync(connection, tx, e2, ct));
                createdIds.Add(await writer.WriteAsync(connection, tx, e3, ct));
                await tx.CommitAsync(ct);
            }

            var results = await Task.WhenAll(
                dispatcherA.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(5), ct),
                dispatcherB.ClaimBatchAsync(10, TimeSpan.FromSeconds(30), baseUtc.AddSeconds(5), ct));

            var claimedForOrder = results[0].Concat(results[1]).Where(m => m.AggregateId == sharedOrderId).ToArray();
            // Chỉ duy nhất sự kiện đầu tiên (e1) được phép claim cho tới khi e1 chuyển sang Published.
            Xunit.Assert.Single(claimedForOrder);
            Xunit.Assert.Equal(e1.EventId, claimedForOrder[0].EventId);
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    private static DateTime TruncateToMs(DateTime utc) =>
        new(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, utc.Millisecond, DateTimeKind.Utc);

    private static async Task<SqlConnection> OpenVerifiedTestConnectionAsync(SqlConnectionFactory factory, CancellationToken ct)
    {
        var connection = await factory.OpenConnectionAsync(ct);
        if (!string.Equals(connection.Database, TestDatabaseGuard.ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            await connection.DisposeAsync();
            throw new InvalidOperationException("Integration test chỉ được chạy trên SingleStoreSupermarket_Test.");
        }

        return connection;
    }

    private static async Task<int> CountByEventIdAsync(SqlConnection connection, Guid eventId, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.OutboxMessages WHERE EventId = @EventId", connection);
        cmd.Parameters.Add("@EventId", SqlDbType.UniqueIdentifier).Value = eventId;
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task ExecuteRawInsertAsync(
        SqlConnection connection,
        Guid eventId,
        string status,
        string payload,
        DateTime? publishedAtUtc,
        Guid? lockToken,
        DateTime? lockedUntilUtc,
        int attemptCount,
        CancellationToken ct,
        int schemaVersion = 1,
        int aggregateId = 999999)
    {
        var now = TruncateToMs(DateTime.UtcNow);
        await using var cmd = new SqlCommand("""
            INSERT INTO dbo.OutboxMessages
            (
                EventId, EventType, SchemaVersion, AggregateType, AggregateId,
                Topic, Payload, Status, OccurredAtUtc, CreatedAtUtc,
                PublishedAtUtc, AttemptCount, NextAttemptAtUtc, LockToken, LockedUntilUtc, LastError
            )
            VALUES
            (
                @EventId, N'OrderCreated', @SchemaVersion, N'Order', @AggregateId,
                N'singlestore/development/v1/admin/orders/events/created', @Payload, @Status, @Now, @Now,
                @PublishedAtUtc, @AttemptCount, @Now, @LockToken, @LockedUntilUtc, NULL
            );
            """, connection);
        cmd.Parameters.Add("@EventId", SqlDbType.UniqueIdentifier).Value = eventId;
        cmd.Parameters.Add("@SchemaVersion", SqlDbType.Int).Value = schemaVersion;
        cmd.Parameters.Add("@AggregateId", SqlDbType.Int).Value = aggregateId;
        cmd.Parameters.Add("@Payload", SqlDbType.NVarChar, -1).Value = payload;
        cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status;
        cmd.Parameters.Add("@Now", SqlDbType.DateTime2).Value = now;
        cmd.Parameters.Add("@PublishedAtUtc", SqlDbType.DateTime2).Value = (object?)publishedAtUtc ?? DBNull.Value;
        cmd.Parameters.Add("@AttemptCount", SqlDbType.Int).Value = attemptCount;
        cmd.Parameters.Add("@LockToken", SqlDbType.UniqueIdentifier).Value = (object?)lockToken ?? DBNull.Value;
        cmd.Parameters.Add("@LockedUntilUtc", SqlDbType.DateTime2).Value = (object?)lockedUntilUtc ?? DBNull.Value;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task CleanupAsync(SqlConnectionFactory factory, IReadOnlyList<long> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return;

        await using var connection = await OpenVerifiedTestConnectionAsync(factory, ct);
        foreach (var id in ids)
        {
            await using var cmd = new SqlCommand("DELETE FROM dbo.OutboxMessages WHERE OutboxMessageId = @Id", connection);
            cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
