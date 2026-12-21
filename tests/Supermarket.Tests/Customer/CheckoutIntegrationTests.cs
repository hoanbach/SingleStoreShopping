using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

[Xunit.Collection("Catalog database integration")]
[Xunit.Trait("Category", "Integration")]
public sealed class CheckoutIntegrationTests
{
    [Xunit.Fact]
    public async Task CommittedOrderCanBeReopenedByIdAfterChangingPagesAndSigningInWithFreshServices()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var username = "m09_" + Guid.NewGuid().ToString("N");
        var password = Guid.NewGuid().ToString("N");
        var customer = new User { Username = username, FullName = "M09 Test", PasswordHash = "", Role = UserRole.Customer };
        var hash = new PasswordHasher<User>().HashPassword(customer, password);
        await f.ExecuteAsync("UPDATE dbo.Users SET Username=@Name,PasswordHash=@Hash WHERE UserId=@Id",
            ("@Name", username), ("@Hash", hash), ("@Id", f.UserA));
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);

        ServiceProvider NewApplication()
        {
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            // Ghi đè factory WPF bằng factory đã qua TestDatabaseGuard trước khi resolve service.
            services.AddSingleton(f.Factory);
            return services.BuildServiceProvider(validateScopes: true);
        }

        OrderReceipt placed;
        using (var app = NewApplication())
        using (var scope = app.CreateScope())
        {
            var services = scope.ServiceProvider;
            var login = await services.GetRequiredService<AuthService>().LoginAsync(username, password, f.Token);
            Xunit.Assert.Equal(f.UserA, login!.UserId);
            var nav = services.GetRequiredService<INavigationService>();
            nav.EnterSession();
            var checkout = services.GetRequiredService<CheckoutService>();
            var result = await checkout.ConfirmAsync(await checkout.GetQuoteAsync(f.Token), f.Token);
            Xunit.Assert.Equal(CheckoutOutcome.Succeeded, result.Outcome);
            placed = result.Receipt!;
            nav.NavigateTo(PageRoute.CustomerOrderDetail, placed.OrderId);
            var detail = services.GetRequiredService<OrderDetailViewModel>();
            await detail.LoadAsync();
            Xunit.Assert.Equal(placed.OrderId, detail.Receipt!.OrderId);
            detail.ShoppingCommand.Execute(null);
            Xunit.Assert.Null(nav.CurrentOrderId);
            nav.NavigateTo(PageRoute.CustomerHistory);
            Xunit.Assert.Null(nav.CurrentOrderId);
            var history = services.GetRequiredService<OrderHistoryViewModel>();
            await history.LoadAsync();
            var saved = Xunit.Assert.Single(history.Orders);
            Xunit.Assert.Equal(placed.OrderId, saved.Summary.OrderId);
            history.OpenOrderCommand.Execute(saved);
            await detail.LoadAsync();
            Xunit.Assert.Equal(placed.TotalAmount, detail.Receipt!.TotalAmount);
        }

        // Sau khi mua, chỉ lấy ảnh từ danh mục hiện tại. Tên và giá vẫn phải là dữ liệu lúc đặt.
        await f.ExecuteAsync("UPDATE dbo.Products SET Name=N'Tên mới',Price=99,IsActive=0,ImageData=0x010203 WHERE ProductId=@P",
            ("@P", f.ProductA));
        using var restarted = NewApplication();
        using var newScope = restarted.CreateScope();
        var fresh = newScope.ServiceProvider;
        var signedIn = await fresh.GetRequiredService<AuthService>().LoginAsync(username, password, f.Token);
        Xunit.Assert.Equal(f.UserA, signedIn!.UserId);
        var navigation = fresh.GetRequiredService<INavigationService>();
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.CustomerHistory);
        var reloadedHistory = fresh.GetRequiredService<OrderHistoryViewModel>();
        await reloadedHistory.LoadAsync();
        var persisted = Xunit.Assert.Single(reloadedHistory.Orders);
        Xunit.Assert.Equal(new OrderSummary(placed.OrderId, placed.OrderDate, 20m, OrderStatus.Pending, 1), persisted.Summary);
        reloadedHistory.OpenOrderCommand.Execute(persisted);
        var reopened = fresh.GetRequiredService<OrderDetailViewModel>();
        await reopened.LoadAsync();
        Xunit.Assert.Null(reopened.ErrorMessage);
        Xunit.Assert.Equal(placed.OrderId, reopened.Receipt!.OrderId);
        Xunit.Assert.Equal(placed.OrderDate, reopened.Receipt.OrderDate);
        Xunit.Assert.Equal(20m, reopened.Receipt.TotalAmount);
        Xunit.Assert.Equal(Xunit.Assert.Single(placed.Lines), Xunit.Assert.Single(reopened.Receipt.Lines));
        Xunit.Assert.Null(reopened.Images[f.ProductA]);
        var withoutImage = await f.Orders.FindAsync(placed.OrderId, f.UserA, f.Token);
        Xunit.Assert.Null(Xunit.Assert.Single(withoutImage!.Lines).ImageData);
        Xunit.Assert.Null(await f.Orders.FindAsync(placed.OrderId, f.UserB, f.Token, includeImages: true));
        Xunit.Assert.Equal(1, await f.OrderCountAsync());
    }

    [Xunit.Fact]
    public async Task OrderHistoryReadsOnlyOwnedOrdersAndBreaksTiesByDescendingOrderId()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        var earlierId = (await f.Orders.PlaceAsync(f.UserA, await f.QuoteAsync(f.UserA), _ => { }, f.Token)).OrderId;
        await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        var laterId = (await f.Orders.PlaceAsync(f.UserA, await f.QuoteAsync(f.UserA), _ => { }, f.Token)).OrderId;
        await f.Cart.AddAsync(f.UserB, f.ProductA, 1, f.Token);
        var other = await f.Orders.PlaceAsync(f.UserB, await f.QuoteAsync(f.UserB), _ => { }, f.Token);

        // Hai đơn cùng thời điểm đặt để kiểm tra sắp xếp ổn định. Chỉ sửa đơn của fixture.
        await f.ExecuteAsync("""
            UPDATE dbo.Orders SET OrderDate = '2026-12-16T10:00:00',
                Status = CASE WHEN OrderId = @Earlier THEN N'Completed' ELSE N'Confirmed' END
            WHERE UserId = @User AND OrderId IN (@Earlier,@Later);
            """, ("@User", f.UserA), ("@Earlier", earlierId), ("@Later", laterId));
        var list = await f.Orders.ListForCustomerAsync(f.UserA, f.Token);
        var date = new DateTime(2026, 12, 16, 10, 0, 0);
        Xunit.Assert.Equal(new OrderSummary[]
        {
            new(laterId, date, 20m, OrderStatus.Confirmed, 1),
            new(earlierId, date, 40m, OrderStatus.Completed, 2)
        }, list);
        Xunit.Assert.Equal(other.OrderId, Xunit.Assert.Single(await f.Orders.ListForCustomerAsync(f.UserB, f.Token)).OrderId);

        await f.ExecuteAsync("UPDATE dbo.Users SET Role=N'Admin' WHERE UserId=@Id", ("@Id", f.UserA));
        Xunit.Assert.Empty(await f.Orders.ListForCustomerAsync(f.UserA, f.Token));
    }

    [Xunit.Fact]
    public async Task CommitWritesSnapshotsSubtractsStockAndOnlyClearsTheOwnedCart()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        await f.Cart.AddAsync(f.UserB, f.ProductA, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA);
        var knownId = 0;
        var receipt = await f.Orders.PlaceAsync(f.UserA, quote, id => knownId = id, f.Token);
        Xunit.Assert.Equal(knownId, receipt.OrderId); Xunit.Assert.Equal(40m, receipt.TotalAmount);
        Xunit.Assert.Equal(OrderStatus.Pending, receipt.Status); Xunit.Assert.Equal("Paid", receipt.PaymentStatus);
        Xunit.Assert.Equal(2, receipt.Lines.Count);
        Xunit.Assert.Equal(1, await f.ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", f.ProductA)));
        Xunit.Assert.Equal(4, await f.ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", f.ProductB)));
        Xunit.Assert.Empty(await f.Cart.GetLinesAsync(f.UserA, f.Token));
        Xunit.Assert.Single(await f.Cart.GetLinesAsync(f.UserB, f.Token));
        await Xunit.Assert.ThrowsAsync<CheckoutReviewException>(() => f.Orders.PlaceAsync(f.UserA, quote, _ => { }, f.Token));
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        await Xunit.Assert.ThrowsAsync<CheckoutReviewException>(() => f.Orders.PlaceAsync(f.UserA, quote, _ => { }, f.Token));
        Xunit.Assert.Equal(1, await f.OrderCountAsync());
        await f.ExecuteAsync("UPDATE dbo.Products SET Name=N'Tên mới',Price=99 WHERE ProductId=@A", ("@A", f.ProductA));
        var persisted = await new OrderRepository(() => f.Factory).FindAsync(receipt.OrderId, f.UserA, f.Token);
        Xunit.Assert.NotNull(persisted); Xunit.Assert.Equal(40m, persisted.TotalAmount);
        Xunit.Assert.Equal(10m, persisted.Lines.Single(l => l.ProductId == f.ProductA).UnitPrice);
        Xunit.Assert.DoesNotContain(persisted.Lines, l => l.ProductName == "Tên mới");
        Xunit.Assert.Null(await f.Orders.FindAsync(receipt.OrderId, f.UserB, f.Token));
    }

    [Xunit.Theory]
    [Xunit.InlineData("price")]
    [Xunit.InlineData("stock")]
    [Xunit.InlineData("insufficient")]
    [Xunit.InlineData("inactive")]
    [Xunit.InlineData("cartQuantity")]
    [Xunit.InlineData("addedLine")]
    [Xunit.InlineData("empty")]
    public async Task ChangedDataRequiresReviewAndNeverMutatesTheCartOrStock(string change)
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        var quote = await f.QuoteAsync(f.UserA);
        if (change == "price") await f.ExecuteAsync("UPDATE dbo.Products SET Price=11 WHERE ProductId=@A", ("@A", f.ProductA));
        if (change == "stock") await f.ExecuteAsync("UPDATE dbo.Products SET StockQuantity=4 WHERE ProductId=@A", ("@A", f.ProductA));
        if (change == "insufficient") await f.ExecuteAsync("UPDATE dbo.Products SET StockQuantity=1 WHERE ProductId=@A", ("@A", f.ProductA));
        if (change == "inactive") await f.ExecuteAsync("UPDATE dbo.Products SET IsActive=0 WHERE ProductId=@A", ("@A", f.ProductA));
        if (change == "cartQuantity") await f.Cart.SetQuantityAsync(f.UserA, quote.Lines[0].CartItemId, 1, 2, f.Token);
        if (change == "addedLine") await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        if (change == "empty") await f.Cart.RemoveAsync(f.UserA, quote.Lines[0].CartItemId, 2, f.Token);
        var before = await f.StateAsync();
        await Xunit.Assert.ThrowsAsync<CheckoutReviewException>(() => f.Orders.PlaceAsync(f.UserA, quote, _ => { }, f.Token));
        Xunit.Assert.Equal(before, await f.StateAsync());
        Xunit.Assert.Equal(0, await f.OrderCountAsync());
    }

    [Xunit.Fact]
    public async Task TwoCustomersCompeteWithoutOversellingOrLosingTheRejectedCart()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        await f.Cart.AddAsync(f.UserB, f.ProductA, 2, f.Token);
        var a = await f.QuoteAsync(f.UserA); var b = await f.QuoteAsync(f.UserB);
        async Task<bool> Place(CheckoutQuote quote)
        {
            try { await new OrderRepository(() => f.Factory).PlaceAsync(quote.Customer.UserId, quote, _ => { }, f.Token); return true; }
            catch (CheckoutReviewException) { return false; }
        }
        var results = await Task.WhenAll(Place(a), Place(b));
        Xunit.Assert.Equal(1, results.Count(success => success)); Xunit.Assert.Equal(1, await f.OrderCountAsync());
        Xunit.Assert.Equal(1, await f.ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", f.ProductA)));
        Xunit.Assert.Empty(await f.Cart.GetLinesAsync(results[0] ? f.UserA : f.UserB, f.Token));
        Xunit.Assert.Equal(2, Xunit.Assert.Single(await f.Cart.GetLinesAsync(results[0] ? f.UserB : f.UserA, f.Token)).Quantity);
    }

    [Xunit.Fact]
    public async Task TwoConnectionsConfirmingTheSameCartCreateExactlyOneOrder()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA);
        async Task<bool> Place()
        {
            try { await new OrderRepository(() => f.Factory).PlaceAsync(f.UserA, quote, _ => { }, f.Token); return true; }
            catch (CheckoutReviewException) { return false; }
        }
        var results = await Task.WhenAll(Place(), Place());
        Xunit.Assert.Equal(1, results.Count(success => success)); Xunit.Assert.Equal(1, await f.OrderCountAsync());
        Xunit.Assert.Equal(2, await f.ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", f.ProductA)));
        Xunit.Assert.Empty(await f.Cart.GetLinesAsync(f.UserA, f.Token));
    }

    [Xunit.Fact]
    public async Task AdminPriceUpdateWaitsForCheckoutLocksAndCannotChangeTheCommittedSnapshot()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA);
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var repository = new OrderRepository(() => f.Factory, stage =>
        {
            if (stage != CheckoutWriteStage.BeforeCommit) return;
            locked.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new InvalidOperationException("Timeout fixture khóa transaction.");
        });
        var checkout = Task.Run(() => repository.PlaceAsync(f.UserA, quote, _ => { }, f.Token), f.Token);
        try
        {
            await locked.Task.WaitAsync(TimeSpan.FromSeconds(5), f.Token);
            await using var connection = await f.Factory.OpenConnectionAsync(f.Token);
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database);
            await using var admin = connection.CreateCommand();
            admin.CommandText = "UPDATE dbo.Products SET Price=19 WHERE ProductId=@ProductId";
            admin.Parameters.Add("@ProductId", SqlDbType.Int).Value = f.ProductA;
            var change = admin.ExecuteNonQueryAsync(f.Token);
            var delay = Task.Delay(100, f.Token);
            Xunit.Assert.Same(delay, await Task.WhenAny(change, delay));
            release.Set();
            var receipt = await checkout; Xunit.Assert.Equal(1, await change);
            Xunit.Assert.Equal(10m, Xunit.Assert.Single(receipt.Lines).UnitPrice);
            Xunit.Assert.Equal(10m, (await f.Orders.FindAsync(receipt.OrderId, f.UserA, f.Token))!.TotalAmount);
            Xunit.Assert.Equal(19m, (await new ProductRepository(() => f.Factory).GetByIdAsync(f.ProductA, f.Token))!.Price);
        }
        finally { release.Set(); await checkout; }
    }

    [Xunit.Theory]
    [Xunit.InlineData("AfterOrderInserted")]
    [Xunit.InlineData("AfterFirstStockUpdate")]
    [Xunit.InlineData("BeforeCommit")]
    public async Task MidTransactionFailureRollsBackOrderItemsStockAndCartTogether(string stage)
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA); var before = await f.StateAsync();
        var repository = new OrderRepository(() => f.Factory, checkpoint =>
        { if (checkpoint.ToString() == stage) throw new InvalidOperationException("Lỗi fixture giữa transaction."); });
        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => repository.PlaceAsync(f.UserA, quote, _ => { }, f.Token));
        Xunit.Assert.Equal(before, await f.StateAsync()); Xunit.Assert.Equal(0, await f.OrderCountAsync());
    }

    [Xunit.Fact]
    public async Task LostCommitResponseIsReconciledAndRepeatedConfirmationReturnsTheSameOrder()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 2, f.Token);
        var repository = new OrderRepository(() => f.Factory, checkpoint =>
        { if (checkpoint == CheckoutWriteStage.AfterCommit) throw new IOException("Giả lập mất phản hồi sau COMMIT."); });
        var session = new UserSession(); session.SetUser(new(f.UserA, "fixture", "M09 A", UserRole.Customer));
        var service = new CheckoutService(new CartService(f.Cart, session), repository, new PaymentSimulator(), session);
        var quote = await service.GetQuoteAsync(f.Token);
        var receipt = await service.ConfirmAsync(quote, f.Token);
        Xunit.Assert.Equal(CheckoutOutcome.Succeeded, receipt.Outcome);
        Xunit.Assert.Contains("xác minh", receipt.Message);
        Xunit.Assert.Equal(receipt.Receipt!.OrderId, (await service.ConfirmAsync(quote, f.Token)).Receipt!.OrderId);
        Xunit.Assert.Equal(1, await f.OrderCountAsync()); Xunit.Assert.Empty(await f.Cart.GetLinesAsync(f.UserA, f.Token));
    }

    [Xunit.Fact]
    public async Task CancellationBeforeCommitRollsBackAndAfterCommitCannotUndoSuccess()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA); var before = await f.StateAsync();
        using var cancelBefore = new CancellationTokenSource();
        var beforeRepository = new OrderRepository(() => f.Factory, stage => { if (stage == CheckoutWriteStage.BeforeCommit) cancelBefore.Cancel(); });
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => beforeRepository.PlaceAsync(f.UserA, quote, _ => { }, cancelBefore.Token));
        Xunit.Assert.Equal(before, await f.StateAsync());
        using var cancelAfter = new CancellationTokenSource();
        var afterRepository = new OrderRepository(() => f.Factory, stage => { if (stage == CheckoutWriteStage.AfterCommit) cancelAfter.Cancel(); });
        var order = await afterRepository.PlaceAsync(f.UserA, quote, _ => { }, cancelAfter.Token);
        Xunit.Assert.True(cancelAfter.IsCancellationRequested);
        Xunit.Assert.NotNull(await f.Orders.FindAsync(order.OrderId, f.UserA, f.Token)); Xunit.Assert.Equal(1, await f.OrderCountAsync());
    }

    [Xunit.Fact]
    public async Task RepositoryEnforcesOwnerAndDatabaseRoleEvenWithAForgedQuote()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        var quote = await f.QuoteAsync(f.UserA); var before = await f.StateAsync();
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Orders.PlaceAsync(f.UserB, quote, _ => { }, f.Token));
        var forged = quote with { Customer = new(f.UserB, "fixtureB", "B", UserRole.Customer) };
        await Xunit.Assert.ThrowsAsync<CheckoutReviewException>(() => f.Orders.PlaceAsync(f.UserB, forged, _ => { }, f.Token));
        await f.ExecuteAsync("UPDATE dbo.Users SET Role=N'Admin' WHERE UserId=@A", ("@A", f.UserA));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Orders.PlaceAsync(f.UserA, quote, _ => { }, f.Token));
        Xunit.Assert.Equal(before, await f.StateAsync()); Xunit.Assert.Equal(0, await f.OrderCountAsync());
    }
}

internal sealed class CheckoutDatabaseFixture : IAsyncDisposable
{
    public SqlConnectionFactory Factory { get; }
    public CartRepository Cart { get; }
    public OrderRepository Orders { get; }
    public int UserA { get; private set; }
    public int UserB { get; private set; }
    public int ProductA { get; private set; }
    public int ProductB { get; private set; }
    private int _category;
    public CancellationToken Token => Xunit.TestContext.Current.CancellationToken;
    private CheckoutDatabaseFixture(SqlConnectionFactory factory)
    { Factory = factory; Cart = new(() => factory); Orders = new(() => factory); }

    public static async Task<CheckoutDatabaseFixture> CreateAsync()
    {
        var fixture = new CheckoutDatabaseFixture(TestDatabaseGuard.FromConfigurationOrSkip());
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            fixture._category = await fixture.ScalarAsync("INSERT dbo.Categories(Name) OUTPUT INSERTED.CategoryId VALUES(@Name)", ("@Name", "M09 " + suffix));
            const string userSql = "INSERT dbo.Users(Username,PasswordHash,FullName,Role) OUTPUT INSERTED.UserId VALUES(@Name,N'fixture only',N'M09 Test',N'Customer')";
            fixture.UserA = await fixture.ScalarAsync(userSql, ("@Name", "m09a_" + suffix));
            fixture.UserB = await fixture.ScalarAsync(userSql, ("@Name", "m09b_" + suffix));
            const string productSql = "INSERT dbo.Products(CategoryId,Name,Price,StockQuantity,IsActive) OUTPUT INSERTED.ProductId VALUES(@Category,@Name,@Price,@Stock,1)";
            fixture.ProductA = await fixture.ScalarAsync(productSql, ("@Category", fixture._category), ("@Name", "M09 A " + suffix), ("@Price", 10m), ("@Stock", 3));
            fixture.ProductB = await fixture.ScalarAsync(productSql, ("@Category", fixture._category), ("@Name", "M09 B " + suffix), ("@Price", 20m), ("@Stock", 5));
            return fixture;
        }
        catch { await fixture.DisposeAsync(); throw; }
    }
    public async Task<CheckoutQuote> QuoteAsync(int userId) => new(Guid.NewGuid(),
        new(userId, "fixture", "M09 Test", UserRole.Customer), await Cart.GetLinesAsync(userId, Token));
    public Task<int> OrderCountAsync() => ScalarAsync("SELECT COUNT(*) FROM dbo.Orders WHERE UserId IN (@A,@B)", ("@A", UserA), ("@B", UserB));
    public async Task<int[]> StateAsync() => [await OrderCountAsync(),
        await ScalarAsync("SELECT COUNT(*) FROM dbo.OrderItems oi JOIN dbo.Orders o ON o.OrderId=oi.OrderId WHERE o.UserId IN (@A,@B)", ("@A", UserA), ("@B", UserB)),
        await ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", ProductA)),
        await ScalarAsync("SELECT StockQuantity FROM dbo.Products WHERE ProductId=@A", ("@A", ProductB)),
        (await Cart.GetLinesAsync(UserA, Token)).Count, (await Cart.GetLinesAsync(UserA, Token)).Sum(l => l.Quantity)];

    public async Task<int> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync(Token);
        await using var command = Command(connection, sql, parameters);
        return (int)(await command.ExecuteScalarAsync(Token))!;
    }
    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync(Token);
        await using var command = Command(connection, sql, parameters); await command.ExecuteNonQueryAsync(Token);
    }
    private async Task<SqlConnection> OpenAsync(CancellationToken token)
    {
        // Mọi SQL ghi fixture đều kiểm tra DB thực tế sau Open, không chỉ tên trong cấu hình.
        var connection = await Factory.OpenConnectionAsync(token);
        if (!string.Equals(connection.Database, TestDatabaseGuard.ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
        { await connection.DisposeAsync(); throw new InvalidOperationException("Fixture chỉ được chạy trên database test đã duyệt."); }
        return connection;
    }
    private static SqlCommand Command(SqlConnection connection, string sql, (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand(); command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = value switch
            {
                int => command.Parameters.Add(name, SqlDbType.Int),
                decimal => command.Parameters.Add(name, SqlDbType.Decimal),
                _ => command.Parameters.Add(name, SqlDbType.NVarChar, 150)
            };
            if (value is decimal) { parameter.Precision = 18; parameter.Scale = 2; }
            parameter.Value = value;
        }
        return command;
    }
    public async ValueTask DisposeAsync()
    {
        await using var connection = await OpenAsync(CancellationToken.None);
        await using var command = Command(connection,
            "DELETE oi FROM dbo.OrderItems oi JOIN dbo.Orders o ON o.OrderId=oi.OrderId WHERE o.UserId IN (@A,@B); " +
            "DELETE dbo.Orders WHERE UserId IN (@A,@B); DELETE ci FROM dbo.CartItems ci JOIN dbo.Carts c ON c.CartId=ci.CartId WHERE c.UserId IN (@A,@B); " +
            "DELETE dbo.Carts WHERE UserId IN (@A,@B); DELETE dbo.Users WHERE UserId IN (@A,@B); " +
            "DELETE dbo.Products WHERE ProductId IN (@P,@Q); DELETE dbo.Categories WHERE CategoryId=@C",
            [("@A", UserA), ("@B", UserB), ("@P", ProductA), ("@Q", ProductB), ("@C", _category)]);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
