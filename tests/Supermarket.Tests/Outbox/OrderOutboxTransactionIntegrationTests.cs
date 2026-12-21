using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Outbox;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Outbox;

/// <summary>
/// Kiểm thử tích hợp M11.2: ghi nguyên tử OrderCreated (Checkout) và OrderStatusChanged (Admin) vào dbo.OutboxMessages.
/// Sử dụng fixture GUID độc lập trên SingleStoreSupermarket_Test và dọn sạch toàn bộ dữ liệu tạm sau mỗi ca.
/// </summary>
[Xunit.Collection("OutboxSqlIntegration")]
[Xunit.Trait("Category", "Integration")]
public sealed class OrderOutboxTransactionIntegrationTests
{
    private const string TestEnvironment = "staging";

    [Xunit.Fact]
    public async Task CheckoutSuccessWritesExactlyOneOrderCreatedEventMatchingCommittedOrderAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var utc = new DateTime(2026, 12, 20, 16, 0, 0, DateTimeKind.Utc);
        var repo = fixture.CreateOrderRepository(utcNow: () => utc);

        var cartItem1 = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 2);
        var cartItem2 = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductBId, 3);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem1, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 2),
            (cartItem2, fixture.ProductBId, fixture.ProductBName, 20000m, 10, 3));

        var receipt = await repo.PlaceAsync(fixture.CustomerAId, quote, _ => { }, fixture.Token);

        // Kiểm tra nghiệp vụ: tồn giảm, giỏ xóa sạch.
        Xunit.Assert.Equal(8, await fixture.GetStockAsync(fixture.ProductAId));
        Xunit.Assert.Equal(7, await fixture.GetStockAsync(fixture.ProductBId));
        Xunit.Assert.Equal(0, await fixture.GetCartItemCountAsync(fixture.CustomerAId));

        // Kiểm tra Outbox: đúng 1 bản ghi OrderCreated khớp dữ liệu Order đã commit và không có PII.
        var events = await fixture.GetOutboxRowsForOrderAsync(receipt.OrderId);
        var row = Xunit.Assert.Single(events);
        Xunit.Assert.Equal(IntegrationEventEnvelope.OrderCreatedEventType, row.EventType);
        Xunit.Assert.Equal("Pending", row.Status);
        Xunit.Assert.Equal(OrderEventTopics.BuildOrderCreatedTopic(TestEnvironment), row.Topic);
        Xunit.Assert.Equal(utc, row.OccurredAtUtc);

        var lowerPayload = row.Payload.ToLowerInvariant();
        Xunit.Assert.DoesNotContain(fixture.CustomerA.Username.ToLowerInvariant(), lowerPayload);
        Xunit.Assert.DoesNotContain(fixture.CustomerA.FullName.ToLowerInvariant(), lowerPayload);
        Xunit.Assert.DoesNotContain("customeruserid", lowerPayload);
        Xunit.Assert.DoesNotContain("email", lowerPayload);
        Xunit.Assert.DoesNotContain("phone", lowerPayload);

        var envelope = OutboxJsonSerializer.Deserialize(row.Payload);
        Xunit.Assert.Equal(row.EventId, envelope.EventId);
        Xunit.Assert.Equal(receipt.OrderId, envelope.AggregateId);
        Xunit.Assert.Equal(DateTimeKind.Utc, envelope.OccurredAtUtc.Kind);
        var created = Xunit.Assert.IsType<OrderCreatedEvent>(envelope.Data);
        Xunit.Assert.Equal(receipt.OrderId, created.OrderId);
        Xunit.Assert.Equal(nameof(OrderStatus.Pending), created.Status);
        Xunit.Assert.Equal(90000m, created.TotalAmount);
        Xunit.Assert.Equal(5, created.ItemCount);
        Xunit.Assert.Equal(utc, created.OccurredAtUtc);
    }

    [Xunit.Theory]
    [Xunit.InlineData(nameof(CheckoutWriteStage.AfterOrderInserted))]
    [Xunit.InlineData(nameof(CheckoutWriteStage.AfterFirstStockUpdate))]
    [Xunit.InlineData(nameof(CheckoutWriteStage.BeforeOutboxWrite))]
    [Xunit.InlineData(nameof(CheckoutWriteStage.BeforeCommit))]
    public async Task CheckoutFailureAtAnyStageRollsBackOrderStockCartAndOutboxTogetherAsync(string stageName)
    {
        var failStage = Enum.Parse<CheckoutWriteStage>(stageName);
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var knownOrderId = 0;
        var repo = fixture.CreateOrderRepository(checkpoint: stage =>
        {
            if (stage == failStage)
                throw new InvalidOperationException($"Simulated failure at {stage}");
        });

        var cartItem1 = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 2);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem1, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 2));

        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.PlaceAsync(fixture.CustomerAId, quote, id => knownOrderId = id, fixture.Token));

        // Toàn bộ thay đổi nghiệp vụ lẫn Outbox đều phải rollback sạch.
        Xunit.Assert.Equal(0, await fixture.GetOrderCountForCustomerAsync(fixture.CustomerAId));
        Xunit.Assert.Equal(10, await fixture.GetStockAsync(fixture.ProductAId));
        Xunit.Assert.Equal(1, await fixture.GetCartItemCountAsync(fixture.CustomerAId));
        if (knownOrderId > 0)
        {
            Xunit.Assert.Empty(await fixture.GetOutboxRowsForOrderAsync(knownOrderId));
        }
    }

    [Xunit.Fact]
    public async Task CheckoutCancellationBeforeCommitRollsBackOrderAndOutboxEventAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(fixture.Token);
        var knownOrderId = 0;
        var repo = fixture.CreateOrderRepository(checkpoint: stage =>
        {
            // Hủy ngay sau khi Outbox đã ghi nhưng trước khi gửi COMMIT.
            if (stage == CheckoutWriteStage.BeforeCommit)
                cts.Cancel();
        });

        var cartItem = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 1);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 1));

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repo.PlaceAsync(fixture.CustomerAId, quote, id => knownOrderId = id, cts.Token));

        Xunit.Assert.Equal(0, await fixture.GetOrderCountForCustomerAsync(fixture.CustomerAId));
        Xunit.Assert.Equal(10, await fixture.GetStockAsync(fixture.ProductAId));
        Xunit.Assert.Equal(1, await fixture.GetCartItemCountAsync(fixture.CustomerAId));
        Xunit.Assert.True(knownOrderId > 0);
        Xunit.Assert.Empty(await fixture.GetOutboxRowsForOrderAsync(knownOrderId));
    }

    [Xunit.Fact]
    public async Task TwoCustomersCheckoutConcurrentlyCreateExactlyOneOrderAndOneEventAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync(stockA: 2);
        var itemA = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 2);
        var itemB = await fixture.AddCartItemAsync(fixture.CustomerBId, fixture.ProductAId, 2);
        var quoteA = fixture.CreateQuote(fixture.CustomerA, (itemA, fixture.ProductAId, fixture.ProductAName, 15000m, 2, 2));
        var quoteB = fixture.CreateQuote(fixture.CustomerB, (itemB, fixture.ProductAId, fixture.ProductAName, 15000m, 2, 2));

        var repoA = fixture.CreateOrderRepository();
        var repoB = fixture.CreateOrderRepository();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<OrderReceipt?> RunAsync(OrderRepository repo, int userId, CheckoutQuote quote)
        {
            await gate.Task.WaitAsync(fixture.Token);
            try { return await repo.PlaceAsync(userId, quote, _ => { }, fixture.Token); }
            catch (CheckoutReviewException) { return null; }
        }

        var tA = RunAsync(repoA, fixture.CustomerAId, quoteA);
        var tB = RunAsync(repoB, fixture.CustomerBId, quoteB);
        gate.SetResult();
        var results = await Task.WhenAll(tA, tB);

        var winner = Xunit.Assert.Single(results, r => r is not null)!;
        Xunit.Assert.Equal(0, await fixture.GetStockAsync(fixture.ProductAId));
        Xunit.Assert.Single(await fixture.GetOutboxRowsForOrderAsync(winner.OrderId));
    }

    [Xunit.Fact]
    public async Task LostCommitResponseAndRepeatedConfirmationDoNotCreateDuplicateEventsAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var item = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 2);
        var quote = fixture.CreateQuote(fixture.CustomerA, (item, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 2));

        var repo = fixture.CreateOrderRepository(checkpoint: stage =>
        {
            if (stage == CheckoutWriteStage.AfterCommit)
                throw new InvalidOperationException("Simulated network drop after COMMIT.");
        });

        var session = new UserSession();
        session.SetUser(fixture.CustomerA);
        var cartService = new CartService(new NoOpCartRepository(), session);
        var checkout = new CheckoutService(cartService, repo, new PaymentSimulator(), session);

        // Lần 1: mất phản hồi sau COMMIT -> đối soát chỉ đọc xác nhận thành công, không đặt lại.
        var first = await checkout.ConfirmAsync(quote, fixture.Token);
        Xunit.Assert.Equal(CheckoutOutcome.Succeeded, first.Outcome);
        Xunit.Assert.NotNull(first.Receipt);

        // Lần 2: lặp lại cùng RequestId -> trả kết quả đã lưu, không tạo đơn hay event thứ 2.
        var second = await checkout.ConfirmAsync(quote, fixture.Token);
        Xunit.Assert.Equal(CheckoutOutcome.Succeeded, second.Outcome);
        Xunit.Assert.Equal(first.Receipt!.OrderId, second.Receipt!.OrderId);

        Xunit.Assert.Equal(1, await fixture.GetOrderCountForCustomerAsync(fixture.CustomerAId));
        Xunit.Assert.Single(await fixture.GetOutboxRowsForOrderAsync(first.Receipt.OrderId));
    }

    [Xunit.Fact]
    public async Task AdminStatusTransitionsWriteExactlyOneEventPerValidStepAndZeroOnInvalidOrUnauthorizedAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var utc = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);
        var repo = fixture.CreateOrderRepository(utcNow: () => utc);

        var cartItem = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 1);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 1));
        var order = await repo.PlaceAsync(fixture.CustomerAId, quote, _ => { }, fixture.Token);

        // 1. Trạng thái kỳ vọng sai (Confirmed khi đang Pending) -> false, 0 event mới.
        Xunit.Assert.False(await repo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Confirmed, fixture.Token));
        // 2. Đơn không tồn tại -> false, 0 event mới.
        Xunit.Assert.False(await repo.AdvanceStatusAsync(fixture.AdminId, 99999999, OrderStatus.Pending, fixture.Token));
        // 3. Không phải Admin -> UnauthorizedAccessException, 0 event mới.
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            repo.AdvanceStatusAsync(fixture.CustomerAId, order.OrderId, OrderStatus.Pending, fixture.Token));
        Xunit.Assert.Single(await fixture.GetOutboxRowsForOrderAsync(order.OrderId));

        // 4. Pending -> Confirmed: tạo đúng 1 OrderStatusChanged.
        Xunit.Assert.True(await repo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Pending, fixture.Token));
        // 5. Confirmed -> Completed: tạo thêm đúng 1 OrderStatusChanged.
        Xunit.Assert.True(await repo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Confirmed, fixture.Token));
        // 6. Đã Completed -> InvalidOperationException, không tạo event.
        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Completed, fixture.Token));

        var allEvents = await fixture.GetOutboxRowsForOrderAsync(order.OrderId);
        Xunit.Assert.Equal(3, allEvents.Count);
        Xunit.Assert.Equal(3, allEvents.Select(e => e.EventId).Distinct().Count());

        var statusEvents = allEvents.Where(e => e.EventType == IntegrationEventEnvelope.OrderStatusChangedEventType).ToArray();
        Xunit.Assert.Equal(2, statusEvents.Length);
        Xunit.Assert.All(statusEvents, e => Xunit.Assert.Equal(OrderEventTopics.BuildOrderStatusChangedTopic(TestEnvironment), e.Topic));

        var firstStatus = Xunit.Assert.IsType<OrderStatusChangedEvent>(OutboxJsonSerializer.Deserialize(statusEvents[0].Payload).Data);
        Xunit.Assert.Equal(new OrderStatusChangedEvent(order.OrderId, "Pending", "Confirmed", utc), firstStatus);

        var secondStatus = Xunit.Assert.IsType<OrderStatusChangedEvent>(OutboxJsonSerializer.Deserialize(statusEvents[1].Payload).Data);
        Xunit.Assert.Equal(new OrderStatusChangedEvent(order.OrderId, "Confirmed", "Completed", utc), secondStatus);
    }

    [Xunit.Fact]
    public async Task TwoConcurrentAdminUpdatesAllowExactlyOneSuccessAndOneStatusChangedEventAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var repoA = fixture.CreateOrderRepository();
        var repoB = fixture.CreateOrderRepository();

        var cartItem = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 1);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 1));
        var order = await repoA.PlaceAsync(fixture.CustomerAId, quote, _ => { }, fixture.Token);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> AdvanceAsync(OrderRepository repo)
        {
            await gate.Task.WaitAsync(fixture.Token);
            return await repo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Pending, fixture.Token);
        }

        var t1 = AdvanceAsync(repoA);
        var t2 = AdvanceAsync(repoB);
        gate.SetResult();
        var results = await Task.WhenAll(t1, t2);

        Xunit.Assert.Single(results, ok => ok);
        var statusEvents = (await fixture.GetOutboxRowsForOrderAsync(order.OrderId))
            .Where(e => e.EventType == IntegrationEventEnvelope.OrderStatusChangedEventType).ToArray();
        Xunit.Assert.Single(statusEvents);
    }

    [Xunit.Theory]
    [Xunit.InlineData(nameof(StatusWriteStage.BeforeOutboxWrite))]
    [Xunit.InlineData(nameof(StatusWriteStage.BeforeCommit))]
    public async Task AdminStatusMidTransactionFailureRollsBackOrderStatusAndOutboxTogetherAsync(string stageName)
    {
        var failStage = Enum.Parse<StatusWriteStage>(stageName);
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        var normalRepo = fixture.CreateOrderRepository();
        var failingRepo = fixture.CreateOrderRepository(statusCheckpoint: stage =>
        {
            if (stage == failStage)
                throw new InvalidOperationException($"Simulated status failure at {stage}");
        });

        var cartItem = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 1);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 1));
        var order = await normalRepo.PlaceAsync(fixture.CustomerAId, quote, _ => { }, fixture.Token);

        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingRepo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Pending, fixture.Token));

        Xunit.Assert.Equal("Pending", await fixture.GetOrderStatusAsync(order.OrderId));
        var statusEvents = (await fixture.GetOutboxRowsForOrderAsync(order.OrderId))
            .Where(e => e.EventType == IntegrationEventEnvelope.OrderStatusChangedEventType).ToArray();
        Xunit.Assert.Empty(statusEvents);
    }

    [Xunit.Fact]
    public async Task AdminStatusCancellationBeforeCommitRollsBackOrderStatusAndOutboxAsync()
    {
        await using var fixture = await OutboxBusinessFixture.CreateAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(fixture.Token);
        var normalRepo = fixture.CreateOrderRepository();
        var cancelingRepo = fixture.CreateOrderRepository(statusCheckpoint: stage =>
        {
            if (stage == StatusWriteStage.BeforeCommit)
                cts.Cancel();
        });

        var cartItem = await fixture.AddCartItemAsync(fixture.CustomerAId, fixture.ProductAId, 1);
        var quote = fixture.CreateQuote(fixture.CustomerA, (cartItem, fixture.ProductAId, fixture.ProductAName, 15000m, 10, 1));
        var order = await normalRepo.PlaceAsync(fixture.CustomerAId, quote, _ => { }, fixture.Token);

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelingRepo.AdvanceStatusAsync(fixture.AdminId, order.OrderId, OrderStatus.Pending, cts.Token));

        Xunit.Assert.Equal("Pending", await fixture.GetOrderStatusAsync(order.OrderId));
        var statusEvents = (await fixture.GetOutboxRowsForOrderAsync(order.OrderId))
            .Where(e => e.EventType == IntegrationEventEnvelope.OrderStatusChangedEventType).ToArray();
        Xunit.Assert.Empty(statusEvents);
    }

    private sealed record StoredOutboxRow(long OutboxMessageId, Guid EventId, string EventType, string Topic, string Payload, string Status, DateTime OccurredAtUtc);

    private sealed class NoOpCartRepository : ICartRepository
    {
        public Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<CartLine>>([]);
        public Task AddAsync(int userId, int productId, int quantity, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetQuantityAsync(int userId, int cartItemId, int expectedQuantity, int quantity, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class OutboxBusinessFixture : IAsyncDisposable
    {
        public SqlConnectionFactory Factory { get; }
        public CancellationToken Token { get; }
        public int AdminId { get; private set; }
        public int CustomerAId { get; private set; }
        public int CustomerBId { get; private set; }
        public SessionUser CustomerA { get; private set; } = null!;
        public SessionUser CustomerB { get; private set; } = null!;
        public int CategoryId { get; private set; }
        public int ProductAId { get; private set; }
        public int ProductBId { get; private set; }
        public string ProductAName { get; private set; } = "";
        public string ProductBName { get; private set; } = "";
        private readonly List<int> _cartIds = [];

        private OutboxBusinessFixture(SqlConnectionFactory factory, CancellationToken token)
        {
            Factory = factory;
            Token = token;
        }

        public static async Task<OutboxBusinessFixture> CreateAsync(int stockA = 10, int stockB = 10)
        {
            var factory = TestDatabaseGuard.FromConfigurationOrSkip();
            var token = Xunit.TestContext.Current.CancellationToken;
            var fixture = new OutboxBusinessFixture(factory, token);
            var tag = Guid.NewGuid().ToString("N")[..10];

            await using var conn = await fixture.OpenVerifiedAsync();
            fixture.AdminId = await InsertUserAsync(conn, $"m112_adm_{tag}", "Admin M11.2", "Admin", token);
            fixture.CustomerAId = await InsertUserAsync(conn, $"m112_ca_{tag}", "Customer A M11.2", "Customer", token);
            fixture.CustomerBId = await InsertUserAsync(conn, $"m112_cb_{tag}", "Customer B M11.2", "Customer", token);
            fixture.CustomerA = new SessionUser(fixture.CustomerAId, $"m112_ca_{tag}", "Customer A M11.2", UserRole.Customer);
            fixture.CustomerB = new SessionUser(fixture.CustomerBId, $"m112_cb_{tag}", "Customer B M11.2", UserRole.Customer);

            fixture.CategoryId = await ScalarIntAsync(conn, "INSERT dbo.Categories(Name) OUTPUT INSERTED.CategoryId VALUES(@N)", token, ("@N", $"M112_Cat_{tag}"));
            fixture.ProductAName = $"M112_ProdA_{tag}";
            fixture.ProductBName = $"M112_ProdB_{tag}";
            fixture.ProductAId = await ScalarIntAsync(conn,
                "INSERT dbo.Products(CategoryId,Name,Price,StockQuantity,IsActive) OUTPUT INSERTED.ProductId VALUES(@C,@N,15000,@S,1)",
                token, ("@C", fixture.CategoryId), ("@N", fixture.ProductAName), ("@S", stockA));
            fixture.ProductBId = await ScalarIntAsync(conn,
                "INSERT dbo.Products(CategoryId,Name,Price,StockQuantity,IsActive) OUTPUT INSERTED.ProductId VALUES(@C,@N,20000,@S,1)",
                token, ("@C", fixture.CategoryId), ("@N", fixture.ProductBName), ("@S", stockB));

            return fixture;
        }

        public OrderRepository CreateOrderRepository(
            Action<CheckoutWriteStage>? checkpoint = null,
            Action<StatusWriteStage>? statusCheckpoint = null,
            Func<DateTime>? utcNow = null) =>
            new(() => Factory, new OutboxSqlWriter(TestEnvironment, utcNow), checkpoint, statusCheckpoint, utcNow);

        public CheckoutQuote CreateQuote(SessionUser customer, params (int CartItemId, int ProductId, string Name, decimal Price, int Stock, int Qty)[] lines) =>
            new(Guid.NewGuid(), customer, lines.Select(l => new CartLine(l.CartItemId, l.ProductId, l.Name, l.Price, l.Qty, l.Stock, true, null)).ToArray());

        public async Task<int> AddCartItemAsync(int userId, int productId, int quantity)
        {
            await using var conn = await OpenVerifiedAsync();
            var cartId = await ScalarNullableIntAsync(conn, "SELECT CartId FROM dbo.Carts WHERE UserId=@U", Token, ("@U", userId));
            if (!cartId.HasValue)
            {
                cartId = await ScalarIntAsync(conn, "INSERT dbo.Carts(UserId) OUTPUT INSERTED.CartId VALUES(@U)", Token, ("@U", userId));
                _cartIds.Add(cartId.Value);
            }
            return await ScalarIntAsync(conn,
                "INSERT dbo.CartItems(CartId,ProductId,Quantity) OUTPUT INSERTED.CartItemId VALUES(@C,@P,@Q)",
                Token, ("@C", cartId.Value), ("@P", productId), ("@Q", quantity));
        }

        public async Task<int> GetStockAsync(int productId)
        {
            await using var conn = await OpenVerifiedAsync();
            return await ScalarIntAsync(conn, "SELECT StockQuantity FROM dbo.Products WHERE ProductId=@P", Token, ("@P", productId));
        }

        public async Task<int> GetCartItemCountAsync(int userId)
        {
            await using var conn = await OpenVerifiedAsync();
            return await ScalarIntAsync(conn,
                "SELECT COUNT(*) FROM dbo.CartItems ci JOIN dbo.Carts c ON c.CartId=ci.CartId WHERE c.UserId=@U", Token, ("@U", userId));
        }

        public async Task<int> GetOrderCountForCustomerAsync(int userId)
        {
            await using var conn = await OpenVerifiedAsync();
            return await ScalarIntAsync(conn, "SELECT COUNT(*) FROM dbo.Orders WHERE UserId=@U", Token, ("@U", userId));
        }

        public async Task<string> GetOrderStatusAsync(int orderId)
        {
            await using var conn = await OpenVerifiedAsync();
            await using var cmd = new SqlCommand("SELECT Status FROM dbo.Orders WHERE OrderId=@O", conn);
            cmd.Parameters.Add("@O", SqlDbType.Int).Value = orderId;
            return (string)(await cmd.ExecuteScalarAsync(Token))!;
        }

        public async Task<IReadOnlyList<StoredOutboxRow>> GetOutboxRowsForOrderAsync(int orderId)
        {
            await using var conn = await OpenVerifiedAsync();
            await using var cmd = new SqlCommand("""
                SELECT OutboxMessageId, EventId, EventType, Topic, Payload, Status, OccurredAtUtc
                FROM dbo.OutboxMessages
                WHERE AggregateType = N'Order' AND AggregateId = @OrderId
                ORDER BY OutboxMessageId ASC;
                """, conn);
            cmd.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
            await using var reader = await cmd.ExecuteReaderAsync(Token);
            var list = new List<StoredOutboxRow>();
            while (await reader.ReadAsync(Token))
            {
                list.Add(new StoredOutboxRow(
                    reader.GetInt64(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    DateTime.SpecifyKind(reader.GetDateTime(6), DateTimeKind.Utc)));
            }
            return list;
        }

        public async ValueTask DisposeAsync()
        {
            await using var conn = await OpenVerifiedAsync();
            // Dọn sạch đúng các dòng do fixture tạo (kể cả OutboxMessages gắn với các Order của fixture).
            await using var cmd = new SqlCommand("""
                DELETE FROM dbo.OutboxMessages
                WHERE AggregateType = N'Order'
                  AND AggregateId IN (SELECT OrderId FROM dbo.Orders WHERE UserId IN (@CA, @CB));
                DELETE FROM dbo.OrderItems WHERE OrderId IN (SELECT OrderId FROM dbo.Orders WHERE UserId IN (@CA, @CB));
                DELETE FROM dbo.Orders WHERE UserId IN (@CA, @CB);
                DELETE FROM dbo.CartItems WHERE CartId IN (SELECT CartId FROM dbo.Carts WHERE UserId IN (@CA, @CB));
                DELETE FROM dbo.Carts WHERE UserId IN (@CA, @CB);
                DELETE FROM dbo.Products WHERE ProductId IN (@PA, @PB);
                DELETE FROM dbo.Categories WHERE CategoryId = @Cat;
                DELETE FROM dbo.Users WHERE UserId IN (@Adm, @CA, @CB);
                """, conn);
            cmd.Parameters.Add("@Adm", SqlDbType.Int).Value = AdminId;
            cmd.Parameters.Add("@CA", SqlDbType.Int).Value = CustomerAId;
            cmd.Parameters.Add("@CB", SqlDbType.Int).Value = CustomerBId;
            cmd.Parameters.Add("@PA", SqlDbType.Int).Value = ProductAId;
            cmd.Parameters.Add("@PB", SqlDbType.Int).Value = ProductBId;
            cmd.Parameters.Add("@Cat", SqlDbType.Int).Value = CategoryId;
            await cmd.ExecuteNonQueryAsync(CancellationToken.None);
        }

        private async Task<SqlConnection> OpenVerifiedAsync()
        {
            var conn = await Factory.OpenConnectionAsync(Token);
            if (!string.Equals(conn.Database, TestDatabaseGuard.ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
            {
                await conn.DisposeAsync();
                throw new InvalidOperationException("Integration test chỉ được chạy trên SingleStoreSupermarket_Test.");
            }
            return conn;
        }

        private static Task<int> InsertUserAsync(SqlConnection conn, string username, string fullName, string role, CancellationToken ct) =>
            ScalarIntAsync(conn,
                "INSERT dbo.Users(Username,PasswordHash,FullName,Role) OUTPUT INSERTED.UserId VALUES(@U,N'm112_hash',@F,@R)",
                ct, ("@U", username), ("@F", fullName), ("@R", role));

        private static async Task<int> ScalarIntAsync(SqlConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
        {
            await using var cmd = new SqlCommand(sql, conn);
            foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
            return (int)(await cmd.ExecuteScalarAsync(ct))!;
        }

        private static async Task<int?> ScalarNullableIntAsync(SqlConnection conn, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
        {
            await using var cmd = new SqlCommand(sql, conn);
            foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
            var res = await cmd.ExecuteScalarAsync(ct);
            return res is int v ? v : null;
        }
    }
}
