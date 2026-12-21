using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Mqtt;
using Supermarket.Infrastructure.Outbox;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Outbox;

/// <summary>
/// Kiểm thử tích hợp M11.3.A: OutboxDispatcher phối hợp OutboxRepository thật trên SingleStoreSupermarket_Test với fake publisher.
/// </summary>
[Xunit.Collection("OutboxSqlIntegration")]
[Xunit.Trait("Category", "Integration")]
public sealed class OutboxDispatcherIntegrationTests
{
    private const string Env = "development";

    [Xunit.Fact]
    public async Task DispatcherPublishesOrderedAggregateEventsAndHandlesRetryWithoutLosingEventIdAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var ct = Xunit.TestContext.Current.CancellationToken;
        var createdIds = new List<long>();
        var pastUtc = TruncateToMs(DateTime.UtcNow.AddMinutes(-2));
        var writer = new OutboxSqlWriter(Env, () => pastUtc);
        var repository = new OutboxRepository(() => factory);

        try
        {
            const int orderId = 900500;
            var created = IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(orderId, nameof(OrderStatus.Pending), 45000m, 2, pastUtc));
            var confirmed = IntegrationEventEnvelope.CreateOrderStatusChanged(
                new OrderStatusChangedEvent(orderId, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), pastUtc.AddSeconds(1)));

            await using (var conn = await OpenVerifiedAsync(factory, ct))
            await using (var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
            {
                createdIds.Add(await writer.WriteAsync(conn, tx, created, ct));
                createdIds.Add(await writer.WriteAsync(conn, tx, confirmed, ct));
                await tx.CommitAsync(ct);
            }

            var publisher = new ToggleableFakePublisher { ShouldFail = true };
            var dispatcher = new OutboxDispatcher(
                repository,
                publisher,
                new OutboxRetryPolicy(TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1), jitterRatio: 0d),
                new MqttPublisherOptions { Environment = Env, Host = "localhost" },
                new OutboxDispatcherOptions { BatchSize = 10, LeaseDuration = TimeSpan.FromSeconds(30) },
                () => DateTime.UtcNow.AddSeconds(-10));

            // Lần 1: broker lỗi -> event 1 chuyển về Pending kèm LastError đã sanitize; event 2 chưa bị claim.
            Xunit.Assert.Equal(0, await dispatcher.RunOnceAsync(ct));
            var afterFail = await ReadRowStateAsync(factory, createdIds[0], ct);
            Xunit.Assert.Equal("Pending", afterFail.Status);
            Xunit.Assert.Equal(1, afterFail.AttemptCount);
            Xunit.Assert.DoesNotContain("SecretPass99", afterFail.LastError ?? "");
            Xunit.Assert.Contains("[REDACTED]", afterFail.LastError ?? "");

            // Lần 2: broker phục hồi -> event 1 được publish với ĐÚNG EventId ban đầu và chuyển Published.
            publisher.ShouldFail = false;
            Xunit.Assert.Equal(1, await dispatcher.RunOnceAsync(ct));
            var afterPublish1 = await ReadRowStateAsync(factory, createdIds[0], ct);
            Xunit.Assert.Equal("Published", afterPublish1.Status);
            Xunit.Assert.NotNull(afterPublish1.PublishedAtUtc);
            Xunit.Assert.Null(afterPublish1.LockToken);
            Xunit.Assert.Equal(created.EventId, OutboxJsonSerializer.Deserialize(publisher.Sent[0].Payload).EventId);

            // Lần 3: event 2 (OrderStatusChanged) mới được mở khóa và publish đúng thứ tự.
            Xunit.Assert.Equal(1, await dispatcher.RunOnceAsync(ct));
            var afterPublish2 = await ReadRowStateAsync(factory, createdIds[1], ct);
            Xunit.Assert.Equal("Published", afterPublish2.Status);
            Xunit.Assert.Equal(confirmed.EventId, OutboxJsonSerializer.Deserialize(publisher.Sent[1].Payload).EventId);
        }
        finally
        {
            await CleanupAsync(factory, createdIds, ct);
        }
    }

    private sealed class ToggleableFakePublisher : IMqttOrderPublisher
    {
        public bool ShouldFail { get; set; }
        public List<(string Topic, string Payload)> Sent { get; } = [];

        public Task PublishAsync(string topic, string payloadJson, CancellationToken cancellationToken = default)
        {
            if (ShouldFail)
                throw new InvalidOperationException("Broker refused connection with Password=SecretPass99;");
            Sent.Add((topic, payloadJson));
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static DateTime TruncateToMs(DateTime utc) =>
        new(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, utc.Millisecond, DateTimeKind.Utc);

    private static async Task<SqlConnection> OpenVerifiedAsync(SqlConnectionFactory factory, CancellationToken ct)
    {
        var conn = await factory.OpenConnectionAsync(ct);
        if (!string.Equals(conn.Database, TestDatabaseGuard.ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            await conn.DisposeAsync();
            throw new InvalidOperationException("Integration test chỉ được chạy trên SingleStoreSupermarket_Test.");
        }
        return conn;
    }

    private static async Task<(string Status, int AttemptCount, DateTime? PublishedAtUtc, Guid? LockToken, string? LastError)>
        ReadRowStateAsync(SqlConnectionFactory factory, long id, CancellationToken ct)
    {
        await using var conn = await OpenVerifiedAsync(factory, ct);
        await using var cmd = new SqlCommand(
            "SELECT Status, AttemptCount, PublishedAtUtc, LockToken, LastError FROM dbo.OutboxMessages WHERE OutboxMessageId=@Id", conn);
        cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        Xunit.Assert.True(await reader.ReadAsync(ct));
        return (
            reader.GetString(0),
            reader.GetInt32(1),
            reader.IsDBNull(2) ? null : reader.GetDateTime(2),
            reader.IsDBNull(3) ? null : reader.GetGuid(3),
            reader.IsDBNull(4) ? null : reader.GetString(4));
    }

    private static async Task CleanupAsync(SqlConnectionFactory factory, IReadOnlyList<long> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return;
        await using var conn = await OpenVerifiedAsync(factory, ct);
        foreach (var id in ids)
        {
            await using var cmd = new SqlCommand("DELETE FROM dbo.OutboxMessages WHERE OutboxMessageId=@Id", conn);
            cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
            await cmd.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
