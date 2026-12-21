using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Customer;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Orders;

[Xunit.Collection("Catalog database integration")]
[Xunit.Trait("Category", "Integration")]
public sealed class AdminOrderIntegrationTests
{
    [Xunit.Fact]
    public async Task AdminAdvancesSequentiallyWhileSnapshotsPaymentCartAndStockStayIntact()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var original = await PlaceAsync(f);
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        await f.ExecuteAsync("UPDATE dbo.Users SET FullName=N'Nguyễn Hà' WHERE UserId=@Id", ("@Id", f.UserA));
        await f.ExecuteAsync("UPDATE dbo.Products SET Name=N'Tên mới',Price=99,IsActive=0 WHERE ProductId=@Id", ("@Id", f.ProductA));
        var before = await f.StateAsync();
        var list = await f.Orders.ListForAdminAsync(f.UserB, f.Token);
        var summary = Xunit.Assert.Single(list, row => row.OrderId == original.OrderId);
        Xunit.Assert.Equal("Nguyễn Hà", summary.CustomerName);
        Xunit.Assert.Equal(2, summary.LineCount);
        Xunit.Assert.Equal(original.TotalAmount, summary.TotalAmount);

        var saved = await f.Orders.FindForAdminAsync(f.UserB, original.OrderId, f.Token);
        Xunit.Assert.Equal(f.UserA, saved!.UserId);
        AssertSnapshot(original, saved);
        // Xác nhận trạng thái kỳ vọng sai không thể bỏ bước hoặc chuyển ngược.
        Xunit.Assert.False(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Confirmed, f.Token));
        Xunit.Assert.True(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Pending, f.Token));
        Xunit.Assert.False(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Pending, f.Token));
        Xunit.Assert.Equal(OrderStatus.Confirmed, (await f.Orders.FindAsync(original.OrderId, f.UserA, f.Token))!.Status);
        Xunit.Assert.True(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Confirmed, f.Token));
        Xunit.Assert.False(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Confirmed, f.Token));
        Xunit.Assert.False(await f.Orders.AdvanceStatusAsync(f.UserB, original.OrderId, OrderStatus.Pending, f.Token));
        var completed = (await f.Orders.FindForAdminAsync(f.UserB, original.OrderId, f.Token))!;
        Xunit.Assert.Equal(OrderStatus.Completed, completed.Status);
        AssertSnapshot(original, completed);
        Xunit.Assert.Equal(before, await f.StateAsync());
    }

    [Xunit.Fact]
    public async Task TwoConnectionsUsingTheSameExpectedStatusAllowExactlyOneUpdatePerStep()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var order = await PlaceAsync(f);
        var before = await f.StateAsync();
        var another = new OrderRepository(() => f.Factory);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> ChangeAsync(OrderRepository repository, OrderStatus expected)
        {
            await start.Task.WaitAsync(f.Token);
            return await repository.AdvanceStatusAsync(f.UserB, order.OrderId, expected, f.Token);
        }
        foreach (var expected in new[] { OrderStatus.Pending, OrderStatus.Confirmed })
        {
            start = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = ChangeAsync(f.Orders, expected);
            var second = ChangeAsync(another, expected);
            start.SetResult();
            var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), f.Token);
            Xunit.Assert.Single(results, result => result);
            Xunit.Assert.Equal(OrderService.NextStatus(expected),
                (await f.Orders.FindForAdminAsync(f.UserB, order.OrderId, f.Token))!.Status);
        }
        Xunit.Assert.Equal(before, await f.StateAsync());
    }

    [Xunit.Fact]
    public async Task SqlRejectsForgedAdminIdentityAndRevokedDatabaseRole()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var order = await PlaceAsync(f);
        var forged = new UserSession();
        forged.SetUser(new SessionUser(f.UserA, "forged", "Forged", UserRole.Admin));
        var service = new OrderService(f.Orders, forged);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAllAsync(f.Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetByIdAsync(order.OrderId, f.Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AdvanceStatusAsync(order.OrderId, OrderStatus.Pending, f.Token));

        forged.Clear();
        forged.SetUser(new SessionUser(f.UserB, "admin", "Admin", UserRole.Admin));
        await f.ExecuteAsync("UPDATE dbo.Users SET Role=N'Customer' WHERE UserId=@Id", ("@Id", f.UserB));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAllAsync(f.Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetByIdAsync(order.OrderId, f.Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AdvanceStatusAsync(order.OrderId, OrderStatus.Pending, f.Token));
        Xunit.Assert.Equal(OrderStatus.Pending, (await f.Orders.FindAsync(order.OrderId, f.UserA, f.Token))!.Status);
    }

    [Xunit.Theory]
    [Xunit.InlineData(0)]
    [Xunit.InlineData(99)]
    [Xunit.InlineData(3)]
    public async Task RepositoryRejectsInvalidOrTerminalExpectedStatus(int status)
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var order = await PlaceAsync(f);
        var before = await f.StateAsync();
        if (status == (int)OrderStatus.Completed)
            await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() =>
                f.Orders.AdvanceStatusAsync(f.UserB, order.OrderId, (OrderStatus)status, f.Token));
        else
            await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                f.Orders.AdvanceStatusAsync(f.UserB, order.OrderId, (OrderStatus)status, f.Token));
        Xunit.Assert.Equal(OrderStatus.Pending, (await f.Orders.FindAsync(order.OrderId, f.UserA, f.Token))!.Status);
        Xunit.Assert.Equal(before, await f.StateAsync());
    }

    [Xunit.Fact]
    public async Task CanceledUpdateDoesNotChangeTheOrder()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var order = await PlaceAsync(f);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            f.Orders.AdvanceStatusAsync(f.UserB, order.OrderId, OrderStatus.Pending, canceled.Token));
        Xunit.Assert.Equal(OrderStatus.Pending, (await f.Orders.FindAsync(order.OrderId, f.UserA, f.Token))!.Status);
    }

    [Xunit.Fact]
    public async Task CustomerHistoryAndDetailRefreshShowTheStatusWrittenByAdmin()
    {
        await using var f = await CheckoutDatabaseFixture.CreateAsync();
        var order = await PlaceAsync(f);
        var session = new UserSession();
        session.SetUser(new SessionUser(f.UserA, "fixture", "M09 Test", UserRole.Customer));
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.CustomerHistory);
        var checkout = new CheckoutService(new CartService(f.Cart, session), f.Orders, new PaymentSimulator(), session);
        using var history = new OrderHistoryViewModel(checkout, navigation, session);
        await history.LoadAsync();
        Xunit.Assert.Equal(OrderStatus.Pending, Xunit.Assert.Single(history.Orders).Summary.Status);
        await f.Orders.AdvanceStatusAsync(f.UserB, order.OrderId, OrderStatus.Pending, f.Token);
        await history.RefreshCommand.ExecuteAsync(null);
        var confirmed = Xunit.Assert.Single(history.Orders);
        Xunit.Assert.Equal(OrderStatus.Confirmed, confirmed.Summary.Status);
        history.OpenOrderCommand.Execute(confirmed);
        using var detail = new OrderDetailViewModel(checkout, navigation, session);
        await detail.LoadAsync();
        Xunit.Assert.Equal(OrderStatus.Confirmed, detail.Receipt!.Status);
        await f.Orders.AdvanceStatusAsync(f.UserB, order.OrderId, OrderStatus.Confirmed, f.Token);
        await detail.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(OrderStatus.Completed, detail.Receipt!.Status);
        detail.BackToHistoryCommand.Execute(null);
        await history.LoadAsync();
        Xunit.Assert.Equal(OrderStatus.Completed, Xunit.Assert.Single(history.Orders).Summary.Status);
    }

    private static async Task<OrderReceipt> PlaceAsync(CheckoutDatabaseFixture f)
    {
        await f.Cart.AddAsync(f.UserA, f.ProductA, 1, f.Token);
        await f.Cart.AddAsync(f.UserA, f.ProductB, 1, f.Token);
        var order = await f.Orders.PlaceAsync(f.UserA, await f.QuoteAsync(f.UserA), _ => { }, f.Token);
        await f.ExecuteAsync("UPDATE dbo.Users SET Role=N'Admin' WHERE UserId=@Id", ("@Id", f.UserB));
        return order;
    }

    private static void AssertSnapshot(OrderReceipt expected, OrderReceipt actual)
    {
        Xunit.Assert.Equal(expected.OrderId, actual.OrderId);
        Xunit.Assert.Equal(expected.UserId, actual.UserId);
        Xunit.Assert.Equal(expected.OrderDate, actual.OrderDate);
        Xunit.Assert.Equal(expected.TotalAmount, actual.TotalAmount);
        Xunit.Assert.Equal("Paid", actual.PaymentStatus);
        Xunit.Assert.Equal(expected.Lines, actual.Lines);
    }
}
