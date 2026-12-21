using System.Data.Common;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;

namespace Supermarket.Tests.Customer;

[Xunit.Trait("Category", "Unit")]
public sealed class CheckoutServiceTests
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;
    [Xunit.Fact]
    public async Task SuccessfulConfirmationIsCachedAndMiniCartWaitsForTheCommit()
    {
        var fixture = new CheckoutTestContext();
        var quote = await fixture.Service.GetQuoteAsync(Token);
        var gate = new TaskCompletionSource<OrderReceipt>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Orders.Write = (_, _, known, _) => { known(41); return gate.Task; };
        var first = fixture.Service.ConfirmAsync(quote, Token);
        var second = fixture.Service.ConfirmAsync(quote, Token);
        var cartRead = fixture.Cart.GetLinesAsync(Token);
        Xunit.Assert.False(cartRead.IsCompleted);
        Xunit.Assert.Equal(1, fixture.Orders.Writes);
        fixture.Rows.Rows.Clear(); gate.SetResult(CheckoutTestContext.Receipt());
        var results = await Task.WhenAll(first, second);
        Xunit.Assert.All(results, result => Xunit.Assert.Equal(CheckoutOutcome.Succeeded, result.Outcome));
        Xunit.Assert.Equal(1, fixture.Payment.Calls); Xunit.Assert.Equal(1, fixture.Orders.Writes);
        Xunit.Assert.Empty(await cartRead);
    }

    [Xunit.Theory]
    [Xunit.InlineData("empty")]
    [Xunit.InlineData("inactive")]
    [Xunit.InlineData("stock")]
    [Xunit.InlineData("price")]
    [Xunit.InlineData("duplicate")]
    [Xunit.InlineData("total")]
    public async Task InvalidCartsNeverReachPaymentOrSqlWrite(string kind)
    {
        var f = new CheckoutTestContext(); var row = f.Rows.Rows[0];
        f.Rows.Rows.Clear();
        if (kind != "empty") f.Rows.Rows.Add(kind switch
        {
            "inactive" => row with { IsActive = false }, "stock" => row with { StockQuantity = 1 },
            "price" => row with { UnitPrice = -1 }, "total" => row with { UnitPrice = 9999999999999999.99m }, _ => row
        });
        if (kind == "duplicate") f.Rows.Rows.Add(row);
        var quote = await f.Service.GetQuoteAsync(Token);
        await Xunit.Assert.ThrowsAsync<CheckoutReviewException>(() => f.Service.ConfirmAsync(quote, Token));
        Xunit.Assert.Equal(0, f.Payment.Calls); Xunit.Assert.Equal(0, f.Orders.Writes);
    }

    [Xunit.Fact]
    public async Task PaymentFailureAndKnownRollbackPreserveCartAndDoNotRepeatAnAttempt()
    {
        var f = new CheckoutTestContext(); f.Payment.Result = false;
        var quote = await f.Service.GetQuoteAsync(Token);
        Xunit.Assert.Equal(CheckoutOutcome.PaymentFailed, (await f.Service.ConfirmAsync(quote, Token)).Outcome);
        await f.Service.ConfirmAsync(quote, Token);
        Xunit.Assert.Equal(1, f.Payment.Calls); Xunit.Assert.Equal(0, f.Orders.Writes); Xunit.Assert.Single(f.Rows.Rows);
        f.Payment.Result = true;
        f.Orders.Write = (_, _, _, _) => throw new CheckoutReviewException("Giá đã thay đổi.");
        Xunit.Assert.Equal(CheckoutOutcome.ReviewRequired, (await f.Service.ConfirmAsync(await f.Service.GetQuoteAsync(Token), Token)).Outcome);
        f.Orders.Write = (_, _, _, _) => throw new CheckoutTestDbException();
        var failed = await f.Service.ConfirmAsync(await f.Service.GetQuoteAsync(Token), Token);
        Xunit.Assert.Equal(CheckoutOutcome.Failed, failed.Outcome); Xunit.Assert.DoesNotContain("secret", failed.Message);
        Xunit.Assert.Single(f.Rows.Rows);
    }

    [Xunit.Fact]
    public async Task UnknownCommitOnlyReadsTheKnownOrderUntilItCanBeResolved()
    {
        var f = new CheckoutTestContext();
        f.Orders.Write = (_, _, known, _) => { known(41); throw new CheckoutCommitException(41, new CheckoutTestDbException()); };
        f.Orders.Read = (_, _, _) => throw new CheckoutTestDbException();
        var quote = await f.Service.GetQuoteAsync(Token);
        Xunit.Assert.Equal(CheckoutOutcome.Unknown, (await f.Service.ConfirmAsync(quote, Token)).Outcome);
        Xunit.Assert.True(f.Service.HasUnresolvedCommit);
        f.Orders.Read = (_, _, _) => throw new ArgumentException("secret configuration");
        var configurationFailure = await f.Service.ConfirmAsync(await f.Service.GetQuoteAsync(Token), Token);
        Xunit.Assert.Equal(CheckoutOutcome.Unknown, configurationFailure.Outcome);
        Xunit.Assert.Contains("#41", configurationFailure.Message); Xunit.Assert.DoesNotContain("secret", configurationFailure.Message);
        Xunit.Assert.Equal(1, f.Orders.Writes); Xunit.Assert.Equal(1, f.Payment.Calls);
        f.Orders.Read = (id, user, _) => Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt() with { OrderId = id, UserId = user });
        var resolved = await f.Service.ResolvePendingAsync(Token);
        Xunit.Assert.Equal(41, resolved.Receipt!.OrderId); Xunit.Assert.Equal(CheckoutOutcome.Succeeded, resolved.Outcome);
        Xunit.Assert.False(f.Service.HasUnresolvedCommit); Xunit.Assert.Equal(1, f.Orders.Writes);
    }

    [Xunit.Fact]
    public async Task MissingReconciledOrderRequiresAFreshRequestInsteadOfAnAutomaticRetry()
    {
        var f = new CheckoutTestContext();
        f.Orders.Write = (_, _, _, _) => throw new CheckoutCommitException(41, new CheckoutTestDbException());
        f.Orders.Read = (_, _, _) => Task.FromResult<OrderReceipt?>(null);
        var quote = await f.Service.GetQuoteAsync(Token);
        Xunit.Assert.Equal(CheckoutOutcome.Failed, (await f.Service.ConfirmAsync(quote, Token)).Outcome);
        await f.Service.ConfirmAsync(quote, Token);
        Xunit.Assert.Equal(1, f.Orders.Writes); Xunit.Assert.False(f.Service.HasUnresolvedCommit);
    }

    [Xunit.Fact]
    public async Task CancellationBeforeCommitNeverReportsSuccessButCommittedResultSurvivesUiCancellation()
    {
        var f = new CheckoutTestContext(); var quote = await f.Service.GetQuoteAsync(Token);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.ConfirmAsync(quote, canceled.Token));
        Xunit.Assert.Equal(0, f.Payment.Calls); Xunit.Assert.Equal(0, f.Orders.Writes);
        using var duringPayment = new CancellationTokenSource();
        f.Payment.Run = token => { duringPayment.Cancel(); return Task.FromCanceled<bool>(token); };
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.ConfirmAsync(quote, duringPayment.Token));
        Xunit.Assert.Equal(0, f.Orders.Writes);
        f.Payment.Run = null;
        using var afterCommit = new CancellationTokenSource();
        f.Orders.Write = (_, _, known, _) => { known(41); afterCommit.Cancel(); return Task.FromResult(CheckoutTestContext.Receipt()); };
        Xunit.Assert.Equal(CheckoutOutcome.Succeeded, (await f.Service.ConfirmAsync(await f.Service.GetQuoteAsync(Token), afterCommit.Token)).Outcome);
    }

    [Xunit.Fact]
    public async Task AccountChangesAndAdminRoleCannotPlaceOrReadAnotherCustomersOrder()
    {
        var f = new CheckoutTestContext(); var quote = await f.Service.GetQuoteAsync(Token);
        f.Session.Clear(); f.Session.SetUser(new SessionUser(3, "customerB", "B", UserRole.Customer));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.ConfirmAsync(quote, Token));
        await f.Service.FindOrderAsync(41, Token);
        Xunit.Assert.Equal(3, f.Orders.LastReadUserId);
        f.Session.Clear(); f.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetQuoteAsync(Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.FindOrderAsync(41, Token));
        Xunit.Assert.Equal(0, f.Orders.Writes);
    }

    [Xunit.Fact]
    public async Task HistoryRequiresCustomerAndRejectsOldSessionResults()
    {
        var f = new CheckoutTestContext();
        var delayed = new TaskCompletionSource<IReadOnlyList<OrderSummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Orders.ReadHistory = (_, _) => delayed.Task;
        var loading = f.Service.GetOrderHistoryAsync(Token);
        Xunit.Assert.Equal(2, f.Orders.LastHistoryUserId);
        f.Session.Clear();
        f.Session.SetUser(new SessionUser(3, "customerB", "Khách B", UserRole.Customer));
        delayed.SetResult([new(41, new DateTime(2026, 12, 16), 30000m, OrderStatus.Pending, 1)]);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => loading);

        f.Orders.ReadHistory = null;
        Xunit.Assert.Empty(await f.Service.GetOrderHistoryAsync(Token));
        Xunit.Assert.Equal(3, f.Orders.LastHistoryUserId);
        f.Session.Clear();
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetOrderHistoryAsync(Token));
        f.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetOrderHistoryAsync(Token));
        Xunit.Assert.Equal(3, f.Orders.LastHistoryUserId);
    }

    [Xunit.Fact]
    public async Task DefaultSimulatorIsExplicitlySuccessfulAndCancellationAware()
    {
        var payment = new PaymentSimulator();
        Xunit.Assert.True(await payment.PayAsync(0, Token));
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => payment.PayAsync(10, canceled.Token));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => payment.PayAsync(-1, Token));
    }
}

internal sealed class CheckoutTestContext
{
    public CartTestRepository Rows { get; } = new();
    public UserSession Session { get; } = new();
    public CheckoutTestOrders Orders { get; } = new();
    public CheckoutTestPayment Payment { get; } = new();
    public CartService Cart { get; }
    public CheckoutService Service { get; }
    public CheckoutTestContext()
    {
        Session.SetUser(new SessionUser(2, "customer", "Khách hàng", UserRole.Customer));
        Cart = new CartService(Rows, Session); Service = new CheckoutService(Cart, Orders, Payment, Session);
    }
    public static OrderReceipt Receipt() => new(41, 2, "Khách hàng", new DateTime(2026, 12, 16, 12, 0, 0),
        30000m, OrderStatus.Pending, "Paid", [new(1, "Cà rốt", 15000m, 2)]);
}
internal sealed class CheckoutTestOrders : IOrderRepository
{
    public int Writes { get; private set; }
    public int LastReadUserId { get; private set; }
    public int LastHistoryUserId { get; private set; }
    public int AdminCalls { get; private set; }
    public int StatusWrites { get; private set; }
    public Func<int, CancellationToken, Task<IReadOnlyList<OrderSummary>>>? ReadAdminOrders { get; set; }
    public Func<int, int, CancellationToken, Task<OrderReceipt?>>? ReadAdminOrder { get; set; }
    public Func<int, int, OrderStatus, CancellationToken, Task<bool>>? AdvanceStatus { get; set; }
    public Func<int, CheckoutQuote, Action<int>, CancellationToken, Task<OrderReceipt>>? Write { get; set; }
    public Func<int, int, CancellationToken, Task<OrderReceipt?>>? Read { get; set; }
    public Func<int, CancellationToken, Task<IReadOnlyList<OrderSummary>>>? ReadHistory { get; set; }
    public Task<OrderReceipt> PlaceAsync(int userId, CheckoutQuote quote, Action<int> identityKnown, CancellationToken cancellationToken = default)
    { Writes++; return Write?.Invoke(userId, quote, identityKnown, cancellationToken) ?? Task.FromResult(CheckoutTestContext.Receipt()); }
    public Task<IReadOnlyList<OrderSummary>> ListForCustomerAsync(int userId, CancellationToken cancellationToken = default)
    {
        LastHistoryUserId = userId;
        return ReadHistory?.Invoke(userId, cancellationToken) ?? Task.FromResult<IReadOnlyList<OrderSummary>>([]);
    }
    public Task<OrderReceipt?> FindAsync(int orderId, int userId, CancellationToken cancellationToken = default,
        bool includeImages = false)
    { LastReadUserId = userId; return Read?.Invoke(orderId, userId, cancellationToken) ?? Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt() with { UserId = userId }); }
    public Task<IReadOnlyList<OrderSummary>> ListForAdminAsync(int adminId, CancellationToken cancellationToken = default)
    {
        AdminCalls++;
        return ReadAdminOrders?.Invoke(adminId, cancellationToken) ?? Task.FromResult<IReadOnlyList<OrderSummary>>([]);
    }
    public Task<OrderReceipt?> FindForAdminAsync(int adminId, int orderId, CancellationToken cancellationToken = default)
    {
        AdminCalls++;
        return ReadAdminOrder?.Invoke(adminId, orderId, cancellationToken) ??
            Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt() with { OrderId = orderId });
    }
    public Task<bool> AdvanceStatusAsync(int adminId, int orderId, OrderStatus expectedStatus, CancellationToken cancellationToken = default)
    {
        AdminCalls++;
        StatusWrites++;
        return AdvanceStatus?.Invoke(adminId, orderId, expectedStatus, cancellationToken) ?? Task.FromResult(true);
    }
}
internal sealed class CheckoutTestPayment : IPaymentSimulator
{
    public int Calls { get; private set; }
    public bool Result { get; set; } = true;
    public Func<CancellationToken, Task<bool>>? Run { get; set; }
    public Task<bool> PayAsync(decimal amount, CancellationToken cancellationToken = default)
    { Calls++; return Run?.Invoke(cancellationToken) ?? Task.FromResult(Result); }
}
internal sealed class CheckoutTestDbException : DbException
{ public CheckoutTestDbException() : base("secret connection details") { } }
