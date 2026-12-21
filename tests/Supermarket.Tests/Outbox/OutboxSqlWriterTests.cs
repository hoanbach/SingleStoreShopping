using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Infrastructure.Outbox;

namespace Supermarket.Tests.Outbox;

public sealed class OutboxSqlWriterTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ConstructorValidatesEnvironmentWithoutHardcoding()
    {
        Xunit.Assert.Throws<ArgumentException>(() => new OutboxSqlWriter(""));
        Xunit.Assert.Throws<ArgumentException>(() => new OutboxSqlWriter("DEV"));
        Xunit.Assert.Throws<ArgumentException>(() => new OutboxSqlWriter("dev/1"));

        var writer = new OutboxSqlWriter("staging", () => SampleUtc);
        Xunit.Assert.NotNull(writer);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task WriteAsyncRejectsNullArgumentsBeforeTouchingSql()
    {
        var writer = new OutboxSqlWriter("development", () => SampleUtc);
        var envelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(1, nameof(OrderStatus.Pending), 10000m, 1, SampleUtc));

        await Xunit.Assert.ThrowsAsync<ArgumentNullException>(() =>
            writer.WriteAsync(null!, null!, envelope, Xunit.TestContext.Current.CancellationToken));

        await using var closedConnection = new SqlConnection();
        await Xunit.Assert.ThrowsAsync<ArgumentNullException>(() =>
            writer.WriteAsync(closedConnection, null!, envelope, Xunit.TestContext.Current.CancellationToken));
    }
}
