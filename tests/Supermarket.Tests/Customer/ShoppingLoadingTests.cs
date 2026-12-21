using System.Data.Common;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

public sealed class ShoppingLoadingTests
{
    [Xunit.Fact]
    public async Task SelectingCategoryDuringPageRefreshKeepsTheCartLoadAndLatestSelection()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        var (session, navigation) = CreateSession();
        using var vm = CreateViewModel(repository, session, navigation);
        await vm.LoadAsync();
        var pendingCart = new TaskCompletionSource<IReadOnlyList<CartLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken cartToken = default;
        repository.CartQuery = token => { cartToken = token; return pendingCart.Task; };
        var refresh = vm.LoadAsync();
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 1);
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 2);
        Xunit.Assert.False(cartToken.IsCancellationRequested);
        pendingCart.SetResult([new CartLine(1, 3, "Gạo", 30000m, 2, 10, true, null)]);
        await refresh;
        await WaitForIdleAsync(vm);
        Xunit.Assert.Equal(2, vm.SelectedCategory?.CategoryId);
        Xunit.Assert.Equal(2, Xunit.Assert.Single(vm.Products).CategoryId);
        Xunit.Assert.Equal(60000m, vm.CartTotal);
        Xunit.Assert.Equal(2, repository.CartCalls);
        Xunit.Assert.Equal(2, repository.ProductCalls); // Chỉ tải đầu và bộ lọc cuối cùng.
    }

    [Xunit.Fact]
    public async Task LatestCategoryWinsEvenIfOldQueryIgnoresCancellation()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        var (session, navigation) = CreateSession();
        using var vm = CreateViewModel(repository, session, navigation);
        await vm.LoadAsync();
        var categories = vm.Categories;
        var cart = vm.CartPreviewLines;
        var oldResult = new TaskCompletionSource<IReadOnlyList<ShoppingProduct>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken oldToken = default;
        repository.Query = (_, id, token) =>
        {
            if (id == 1) { oldToken = token; return oldResult.Task; }
            return Task.FromResult<IReadOnlyList<ShoppingProduct>>(repository.Rows.Where(p => p.CategoryId == id).ToArray());
        };
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 1);
        Xunit.Assert.True(vm.IsBusy);
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 2);
        await WaitForIdleAsync(vm);
        Xunit.Assert.True(oldToken.IsCancellationRequested);
        Xunit.Assert.Equal(2, Xunit.Assert.Single(vm.Products).CategoryId);
        oldResult.SetResult([repository.Rows[0]]);
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(2, Xunit.Assert.Single(vm.Products).CategoryId);
        Xunit.Assert.Same(categories, vm.Categories); Xunit.Assert.Same(cart, vm.CartPreviewLines);
        Xunit.Assert.Equal(1, repository.CategoryCalls); Xunit.Assert.Equal(1, repository.CartCalls);

        repository.Query = null;
        vm.SearchText = "Cà";
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 1);
        await WaitForIdleAsync(vm);
        var calls = repository.ProductCalls;
        await Task.Delay(350, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(calls, repository.ProductCalls);
        Xunit.Assert.Equal(("Cà", (int?)1), repository.Queries[^1]);
        Xunit.Assert.Equal("Cà rốt", Xunit.Assert.Single(vm.Products).Name);
    }

    [Xunit.Fact]
    public async Task FailureCancellationEmptyAndReturnToShoppingReleaseBusyState()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        var (session, navigation) = CreateSession();
        using var vm = CreateViewModel(repository, session, navigation);
        repository.Query = (_, _, _) => Task.FromException<IReadOnlyList<ShoppingProduct>>(new TestDbException());
        await vm.LoadAsync();
        Xunit.Assert.False(vm.IsBusy); Xunit.Assert.NotNull(vm.ErrorMessage); Xunit.Assert.False(vm.IsEmpty);
        repository.Query = (_, _, _) => Task.FromResult<IReadOnlyList<ShoppingProduct>>([]);
        await vm.LoadAsync();
        Xunit.Assert.Null(vm.ErrorMessage); Xunit.Assert.True(vm.IsEmpty);

        var pending = new TaskCompletionSource<IReadOnlyList<ShoppingProduct>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.Query = (_, _, _) => pending.Task;
        var loading = vm.LoadAsync();
        Xunit.Assert.True(vm.IsBusy);
        navigation.NavigateTo(PageRoute.CustomerCart); vm.CancelPendingLoad();
        Xunit.Assert.False(vm.IsBusy);
        repository.Query = null;
        navigation.NavigateTo(PageRoute.CustomerShopping);
        await vm.LoadAsync();
        pending.SetResult([]);
        await loading;
        Xunit.Assert.NotEmpty(vm.Products); Xunit.Assert.False(vm.IsBusy);
    }

    [Xunit.Fact]
    public async Task FilterReadsCurrentPricesAndRefreshUpdatesMetadataWithoutExtraSelectionQuery()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        var (session, navigation) = CreateSession();
        using var vm = CreateViewModel(repository, session, navigation);
        await vm.LoadAsync();
        repository.Rows = [repository.Rows[0] with { Price = 19000m, StockQuantity = 1 }];
        vm.SelectedCategory = vm.Categories.Single(c => c.CategoryId == 1);
        await WaitForIdleAsync(vm);
        Xunit.Assert.Equal(19000m, Xunit.Assert.Single(vm.Products).Price);
        Xunit.Assert.Equal(1, vm.Products[0].StockQuantity);
        var calls = repository.ProductCalls;
        await vm.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(calls + 1, repository.ProductCalls);
        Xunit.Assert.Equal(2, repository.CategoryCalls); Xunit.Assert.Equal(2, repository.CartCalls);
        Xunit.Assert.Equal(1, vm.SelectedCategory?.CategoryId);
    }

    internal static (UserSession Session, NavigationService Navigation) CreateSession()
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(2, "customer", "Khách hàng", UserRole.Customer));
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        return (session, navigation);
    }

    internal static ShoppingViewModel CreateViewModel(ObservedShoppingRepositories repository, UserSession session,
        NavigationService navigation, IProductDetailDialogService? detail = null) =>
        new(new CustomerCatalogService(repository, repository, session), new CartService(repository, session),
            detail ?? new DetailDialog(), navigation, session);

    internal static async Task WaitForIdleAsync(ShoppingViewModel vm)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (vm.IsBusy) await Task.Delay(5, timeout.Token);
    }

    private sealed class DetailDialog : IProductDetailDialogService { public int? Show(ShoppingProduct product) => null; }
    private sealed class TestDbException : DbException;
}
