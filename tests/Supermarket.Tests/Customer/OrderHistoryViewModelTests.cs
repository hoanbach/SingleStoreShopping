using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

public sealed class OrderHistoryViewModelTests
{
    [Xunit.Fact]
    public async Task ListFiltersByOrderCodeAndStatusAndOpensOnlyAVisibleOrder()
    {
        var f = new CheckoutTestContext();
        var navigation = OpenHistory(f);
        var date = new DateTime(2026, 12, 16);
        f.Orders.ReadHistory = (_, _) => Task.FromResult<IReadOnlyList<OrderSummary>>(
            [new(68, date, 85000m, OrderStatus.Pending, 2), new(53, date, 20000m, OrderStatus.Confirmed, 1)]);
        using var history = new OrderHistoryViewModel(f.Service, navigation, f.Session);
        await history.LoadAsync();
        Xunit.Assert.Equal(2, f.Orders.LastHistoryUserId);
        Xunit.Assert.Equal(new[] { 68, 53 }, history.Orders.Select(row => row.Summary.OrderId));
        Xunit.Assert.Equal(68, history.TrackedOrder!.Summary.OrderId);
        var hiddenRow = history.Orders[0];

        history.SelectedFilter = history.Filters.Single(filter => filter.Status == OrderStatus.Confirmed);
        history.SearchText = "#68";
        Xunit.Assert.Empty(history.Orders);
        Xunit.Assert.Equal("Không tìm thấy đơn hàng phù hợp.", history.StatusMessage);
        Xunit.Assert.False(history.OpenOrderCommand.CanExecute(hiddenRow));
        history.OpenOrderCommand.Execute(hiddenRow);
        Xunit.Assert.Equal(PageRoute.CustomerHistory, navigation.CurrentPage);

        history.SearchText = "  #53  ";
        var row = Xunit.Assert.Single(history.Orders);
        Xunit.Assert.Equal(OrderStatus.Confirmed, Xunit.Assert.Single(history.TrackingSteps, step => step.IsCurrent).Status);
        history.OpenOrderCommand.Execute(row);
        Xunit.Assert.Equal(PageRoute.CustomerOrderDetail, navigation.CurrentPage);
        Xunit.Assert.Equal(53, navigation.CurrentOrderId);
    }

    [Xunit.Fact]
    public async Task ReenteringHistoryCancelsThePreviousLoadAndKeepsTheNewResult()
    {
        var f = new CheckoutTestContext();
        var navigation = OpenHistory(f);
        var delayed = new TaskCompletionSource<IReadOnlyList<OrderSummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldToken = CancellationToken.None;
        f.Orders.ReadHistory = (_, token) =>
        {
            oldToken = token;
            return delayed.Task;
        };
        using var history = new OrderHistoryViewModel(f.Service, navigation, f.Session);
        var oldLoad = history.LoadAsync();
        Xunit.Assert.True(history.IsBusy);
        Xunit.Assert.False(history.RefreshCommand.CanExecute(null));
        navigation.NavigateTo(PageRoute.CustomerShopping);
        history.CancelPendingLoad();
        Xunit.Assert.True(oldToken.IsCancellationRequested);
        Xunit.Assert.Empty(history.Orders);

        navigation.NavigateTo(PageRoute.CustomerHistory);
        var latest = new OrderSummary(68, new DateTime(2026, 12, 16), 85000m, OrderStatus.Pending, 2);
        f.Orders.ReadHistory = (_, _) => Task.FromResult<IReadOnlyList<OrderSummary>>([latest]);
        await history.LoadAsync();
        delayed.SetResult([latest with { OrderId = 50 }]);
        await oldLoad.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(latest, Xunit.Assert.Single(history.Orders).Summary);
        Xunit.Assert.False(history.IsBusy);
        Xunit.Assert.Null(history.ErrorMessage);
    }

    [Xunit.Fact]
    public async Task ConnectionErrorIsSafeAndRefreshCanShowAnEmptyHistory()
    {
        var f = new CheckoutTestContext();
        var navigation = OpenHistory(f);
        f.Orders.ReadHistory = (_, _) => Task.FromException<IReadOnlyList<OrderSummary>>(new CheckoutTestDbException());
        using var history = new OrderHistoryViewModel(f.Service, navigation, f.Session);
        await history.LoadAsync();
        Xunit.Assert.NotNull(history.ErrorMessage);
        Xunit.Assert.DoesNotContain("secret connection details", history.StatusMessage);
        Xunit.Assert.True(history.RefreshCommand.CanExecute(null));
        f.Orders.ReadHistory = null;
        await history.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Null(history.ErrorMessage);
        Xunit.Assert.Equal("Bạn chưa có đơn hàng nào.", history.StatusMessage);
    }

    private static NavigationService OpenHistory(CheckoutTestContext f)
    {
        var navigation = new NavigationService(f.Session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.CustomerHistory);
        return navigation;
    }
}
