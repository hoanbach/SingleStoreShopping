using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Services;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

[Xunit.Trait("Category", "Unit")]
public sealed class CheckoutViewModelTests
{
    [Xunit.Fact]
    public async Task CommandsExposeBusyStateAndBlockFastRepeatedConfirmation()
    {
        var f = new CheckoutTestContext();
        using var vm = new CheckoutViewModel(f.Service, f.Session);
        var changes = new List<string?>(); vm.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        await vm.LoadAsync(); Xunit.Assert.True(vm.CanConfirm); Xunit.Assert.Equal(30000m, vm.Total);
        var pending = new TaskCompletionSource<OrderReceipt>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Orders.Write = (_, _, _, _) => pending.Task;
        var first = vm.ConfirmCommand.ExecuteAsync(null);
        Xunit.Assert.True(vm.IsBusy); Xunit.Assert.False(vm.ConfirmCommand.CanExecute(null));
        await vm.ConfirmCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(1, f.Orders.Writes); Xunit.Assert.Equal(1, f.Payment.Calls);
        pending.SetResult(CheckoutTestContext.Receipt()); await first;
        Xunit.Assert.False(vm.IsBusy); Xunit.Assert.True(vm.IsSuccessful); Xunit.Assert.False(vm.CanConfirm);
        Xunit.Assert.Contains(nameof(vm.IsBusy), changes); Xunit.Assert.Contains(nameof(vm.Lines), changes);
        Xunit.Assert.Contains(nameof(vm.Receipt), changes); Xunit.Assert.Contains(nameof(vm.CanConfirm), changes);
    }

    [Xunit.Fact]
    public async Task PriceChangeRefreshesDisplayedValuesAndRequiresExplicitReviewBeforeConfirmingAgain()
    {
        var f = new CheckoutTestContext();
        using var vm = new CheckoutViewModel(f.Service, f.Session); await vm.LoadAsync();
        f.Orders.Write = (_, _, _, _) =>
        {
            f.Rows.Rows[0] = f.Rows.Rows[0] with { UnitPrice = 17000m, StockQuantity = 4 };
            throw new CheckoutReviewException("Giá và tồn kho đã thay đổi. Hãy xem lại.");
        };
        await vm.ConfirmCommand.ExecuteAsync(null);
        Xunit.Assert.True(vm.NeedsReview); Xunit.Assert.False(vm.CanConfirm); Xunit.Assert.Equal(34000m, vm.Total);
        await vm.ConfirmCommand.ExecuteAsync(null); Xunit.Assert.Equal(1, f.Orders.Writes);
        vm.AcknowledgeCommand.Execute(null); Xunit.Assert.True(vm.CanConfirm);
        f.Orders.Write = (_, _, _, _) => Task.FromResult(CheckoutTestContext.Receipt() with { TotalAmount = 34000m });
        await vm.ConfirmCommand.ExecuteAsync(null); Xunit.Assert.True(vm.IsSuccessful);
    }

    [Xunit.Fact]
    public async Task UnknownCommitDisablesRefreshAndPlaceButAllowsReadOnlyResolution()
    {
        var f = new CheckoutTestContext();
        f.Orders.Write = (_, _, _, _) => throw new CheckoutCommitException(41, new CheckoutTestDbException());
        f.Orders.Read = (_, _, _) => throw new CheckoutTestDbException();
        using var vm = new CheckoutViewModel(f.Service, f.Session); await vm.LoadAsync(); await vm.ConfirmCommand.ExecuteAsync(null);
        Xunit.Assert.True(vm.IsUnknown); Xunit.Assert.False(vm.CanConfirm); Xunit.Assert.False(vm.RefreshCommand.CanExecute(null));
        Xunit.Assert.True(vm.ResolveCommand.CanExecute(null)); Xunit.Assert.DoesNotContain("secret", vm.Message!);
        using var reopened = new CheckoutViewModel(f.Service, f.Session); await reopened.LoadAsync();
        Xunit.Assert.True(reopened.IsUnknown); Xunit.Assert.Equal(1, f.Orders.Writes);
        f.Orders.Read = (_, _, _) => Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt());
        await reopened.ResolveCommand.ExecuteAsync(null); Xunit.Assert.True(reopened.IsSuccessful); Xunit.Assert.False(reopened.IsUnknown);
        Xunit.Assert.Equal(1, f.Orders.Writes);
    }

    [Xunit.Fact]
    public async Task CanceledReadAndOldSessionsCannotApplyLateResultsOrLeakConnectionDetails()
    {
        var f = new CheckoutTestContext();
        using var vm = new CheckoutViewModel(f.Service, f.Session);
        f.Rows.Read = _ => throw new CheckoutTestDbException();
        await vm.LoadAsync(); Xunit.Assert.False(vm.IsBusy); Xunit.Assert.False(vm.CanConfirm); Xunit.Assert.DoesNotContain("secret", vm.Message!);
        f.Rows.Read = null; await vm.LoadAsync();
        var pending = new TaskCompletionSource<OrderReceipt>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Orders.Write = (_, _, _, _) => pending.Task;
        var confirmation = vm.ConfirmCommand.ExecuteAsync(null);
        vm.CancelPending(); f.Session.Clear(); f.Session.SetUser(new SessionUser(3, "other", "Khách B", UserRole.Customer));
        pending.SetResult(CheckoutTestContext.Receipt()); await confirmation;
        Xunit.Assert.Null(vm.Receipt); Xunit.Assert.False(vm.IsBusy); Xunit.Assert.False(vm.CanConfirm);
    }

    [Xunit.Fact]
    public async Task CartReloadsAfterCheckoutAndRoutesToTheOwnedOrderThenShoppingReloadsMiniCart()
    {
        var f = new CheckoutTestContext(); var navigation = new NavigationService(f.Session); navigation.EnterSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        var dialog = new CheckoutTestDialog(() => { f.Rows.Rows.Clear(); return CheckoutTestContext.Receipt(); });
        using var cart = new CartViewModel(f.Cart, navigation, f.Session, dialog);
        await cart.LoadAsync(); Xunit.Assert.True(cart.CheckoutCommand.CanExecute(null));
        await cart.CheckoutCommand.ExecuteAsync(null);
        Xunit.Assert.Empty(cart.Lines); Xunit.Assert.Equal(PageRoute.CustomerOrderDetail, navigation.CurrentPage);
        Xunit.Assert.Equal(41, navigation.CurrentOrderId); Xunit.Assert.False(cart.CheckoutCommand.CanExecute(null));
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        using var shopping = new ShoppingViewModel(new CustomerCatalogService(repository, repository, f.Session), f.Cart,
            new Detail(), navigation, f.Session);
        navigation.NavigateTo(PageRoute.CustomerShopping); await shopping.LoadAsync();
        Xunit.Assert.Equal(0, shopping.CartItemCount); Xunit.Assert.Equal(0m, shopping.CartTotal);
    }

    [Xunit.Fact]
    public async Task ReadOnlyOrderDetailIgnoresLateResultsAfterNavigationAndLogout()
    {
        var f = new CheckoutTestContext(); var navigation = new NavigationService(f.Session); navigation.EnterSession(); navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        using var vm = new OrderDetailViewModel(f.Service, navigation, f.Session);
        await vm.LoadAsync(); Xunit.Assert.Equal(41, vm.Receipt!.OrderId); Xunit.Assert.Equal("Chờ xác nhận", vm.StatusText);
        var pending = new TaskCompletionSource<OrderReceipt?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Orders.Read = (_, _, _) => pending.Task;
        var loading = vm.LoadAsync(); navigation.NavigateTo(PageRoute.CustomerCart); vm.CancelPendingLoad();
        f.Session.Clear(); navigation.ResetToLogin();
        pending.SetResult(CheckoutTestContext.Receipt()); await loading;
        Xunit.Assert.Null(vm.Receipt); Xunit.Assert.False(vm.IsBusy);
    }

    [Xunit.Fact]
    public void CheckoutLifetimeIsPerSessionAndResolvingItDoesNotReadSqlConfiguration()
    {
        var registrations = new ServiceCollection(); App.ConfigureServices(registrations);
        using var provider = registrations.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var first = provider.CreateScope(); using var second = provider.CreateScope();
        var a = first.ServiceProvider.GetRequiredService<CheckoutService>();
        Xunit.Assert.Same(a, first.ServiceProvider.GetRequiredService<CheckoutService>());
        Xunit.Assert.NotSame(a, second.ServiceProvider.GetRequiredService<CheckoutService>());
        Xunit.Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<CheckoutService>());
    }

    [Xunit.Fact]
    public void ShellUsesTheCurrentOrderIdOnFirstRouteAndReloadsWhenOnlyTheIdChanges()
    {
        var f = new CheckoutTestContext(); var navigation = new NavigationService(f.Session); navigation.EnterSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        using var shopping = new ShoppingViewModel(new CustomerCatalogService(repository, repository, f.Session), f.Cart, new Detail(), navigation, f.Session);
        using var cart = new CartViewModel(f.Cart, navigation, f.Session);
        using var order = new OrderDetailViewModel(f.Service, navigation, f.Session);
        using var shell = new CustomerShellViewModel(navigation, new Dialogs(), f.Session, shopping, cart, order);
        f.Orders.Read = (id, _, _) => Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt() with { OrderId = id });
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        Xunit.Assert.Same(order, shell.CurrentPageViewModel); Xunit.Assert.Equal(41, order.Receipt!.OrderId);
        shell.ShoppingCommand.Execute(null);
        Xunit.Assert.Same(shopping, shell.CurrentPageViewModel);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        Xunit.Assert.Null(order.Receipt);
        shell.HistoryCommand.Execute(null);
        Xunit.Assert.Equal(PageRoute.CustomerHistory, navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        Xunit.Assert.Equal(41, order.Receipt!.OrderId);
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 42); Xunit.Assert.Equal(42, order.Receipt!.OrderId);
        shell.Dispose(); navigation.NavigateTo(PageRoute.CustomerOrderDetail, 43);
        Xunit.Assert.Equal(42, order.Receipt!.OrderId);
    }
    private sealed class Detail : IProductDetailDialogService { public int? Show(ShoppingProduct product) => null; }
    private sealed class Dialogs : IDialogService
    {
        public bool Confirm(string title, string message) => true;
        public void ShowError(string title, string message) { }
        public void CloseOpenDialogs() { }
    }
}
internal sealed class CheckoutTestDialog(Func<OrderReceipt?> show) : ICheckoutDialogService
{ public OrderReceipt? Show() => show(); }
