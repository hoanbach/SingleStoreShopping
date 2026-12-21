using System.Data.Common;
using Supermarket.Core.DTOs;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

public sealed class CartViewModelTests
{
    [Xunit.Fact]
    public async Task QuantityEditsReuseRowValidateBoundsAndRemovePersists()
    {
        var repository = new CartTestRepository();
        var (session, navigation) = ShoppingLoadingTests.CreateSession();
        navigation.NavigateTo(PageRoute.CustomerCart);
        using var vm = new CartViewModel(new CartService(repository, session), navigation, session);
        await vm.LoadAsync();
        var collection = vm.Lines;
        var row = Xunit.Assert.Single(vm.Lines);
        await vm.IncreaseCommand.ExecuteAsync(row);
        Xunit.Assert.Equal(3, row.Quantity); Xunit.Assert.Equal(45000m, vm.Total);
        Xunit.Assert.Same(collection, vm.Lines); Xunit.Assert.Same(row, vm.Lines[0]);
        Xunit.Assert.Equal(2, repository.LastExpected);
        await vm.DecreaseCommand.ExecuteAsync(row);
        Xunit.Assert.Equal(2, row.Quantity);
        foreach (var invalid in new[] { "0", "-1", "1.5", "2147483648", "6", "" })
        {
            row.QuantityText = invalid;
            Xunit.Assert.False(vm.ApplyQuantityCommand.CanExecute(row));
            Xunit.Assert.NotNull(row.ValidationMessage);
        }
        row.QuantityText = "5";
        await vm.ApplyQuantityCommand.ExecuteAsync(row);
        Xunit.Assert.Equal(5, row.Quantity); Xunit.Assert.False(vm.IncreaseCommand.CanExecute(row));
        row.QuantityText = "1"; await vm.ApplyQuantityCommand.ExecuteAsync(row);
        Xunit.Assert.False(vm.DecreaseCommand.CanExecute(row));
        await vm.RemoveCommand.ExecuteAsync(row);
        Xunit.Assert.Empty(repository.Rows); Xunit.Assert.True(vm.IsEmpty); Xunit.Assert.Equal(0m, vm.Total);
    }

    [Xunit.Fact]
    public async Task UnavailableLinesStayUntilCustomerEditsOrRemovesThem()
    {
        var repository = new CartTestRepository();
        repository.Rows.Clear();
        repository.Rows.AddRange([new(1, 1, "Thiếu tồn", 10m, 8, 3, true, null),
            new(2, 2, "Hết hàng", 20m, 2, 0, true, null), new(3, 3, "Ngừng bán", 30m, 1, 4, false, null)]);
        var (session, navigation) = ShoppingLoadingTests.CreateSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        using var vm = new CartViewModel(new CartService(repository, session), navigation, session);
        await vm.LoadAsync();
        Xunit.Assert.Equal(8, vm.Lines[0].Quantity); Xunit.Assert.True(vm.HasUnavailableItems);
        foreach (var row in vm.Lines)
        {
            Xunit.Assert.False(vm.IncreaseCommand.CanExecute(row));
            Xunit.Assert.False(vm.DecreaseCommand.CanExecute(row));
            Xunit.Assert.True(vm.RemoveCommand.CanExecute(row));
        }
        vm.Lines[0].QuantityText = "3"; await vm.ApplyQuantityCommand.ExecuteAsync(vm.Lines[0]);
        Xunit.Assert.Equal(3, vm.Lines[0].Quantity); Xunit.Assert.True(vm.Lines[0].IsAvailable);
        repository.Rows[0] = repository.Rows[0] with { StockQuantity = 0 };
        await vm.DecreaseCommand.ExecuteAsync(vm.Lines[0]);
        Xunit.Assert.Equal(3, vm.Lines[0].Quantity); Xunit.Assert.False(vm.Lines[0].CanEditQuantity);
        Xunit.Assert.NotNull(vm.ErrorMessage); Xunit.Assert.False(vm.IsWriting);
    }

    [Xunit.Fact]
    public async Task FastClicksProduceOneWriteAndMiniCartWaitsForTheCommittedResult()
    {
        var repository = new CartTestRepository { IgnoreWriteCancellation = true };
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.Write = _ => gate.Task;
        var (session, navigation) = ShoppingLoadingTests.CreateSession();
        var service = new CartService(repository, session);
        var observed = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        using var shopping = new ShoppingViewModel(new CustomerCatalogService(observed, observed, session), service, new Detail(), navigation, session);
        await shopping.LoadAsync();
        navigation.NavigateTo(PageRoute.CustomerCart);
        using var cart = new CartViewModel(service, navigation, session);
        await cart.LoadAsync();
        var row = cart.Lines[0];
        var write = cart.IncreaseCommand.ExecuteAsync(row);
        await cart.DecreaseCommand.ExecuteAsync(row); await cart.RemoveCommand.ExecuteAsync(row);
        Xunit.Assert.True(cart.IsWriting); Xunit.Assert.Equal(1, repository.WriteCalls);
        navigation.NavigateTo(PageRoute.CustomerShopping); cart.CancelPendingLoad();
        var loadingMiniCart = shopping.LoadAsync();
        Xunit.Assert.False(loadingMiniCart.IsCompleted);
        gate.SetResult();
        await write; await loadingMiniCart;
        Xunit.Assert.Equal(3, shopping.CartItemCount); Xunit.Assert.Equal(45000m, shopping.CartTotal);
        Xunit.Assert.False(cart.IsWriting);
    }

    [Xunit.Fact]
    public async Task ReadCancellationAndDatabaseErrorsDoNotLeakDetailsOrKeepBusy()
    {
        var repository = new CartTestRepository();
        var (session, navigation) = ShoppingLoadingTests.CreateSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        using var vm = new CartViewModel(new CartService(repository, session), navigation, session);
        repository.Read = _ => Task.FromException<IReadOnlyList<CartLine>>(new TestDbException());
        await vm.LoadAsync();
        Xunit.Assert.False(vm.IsBusy); Xunit.Assert.NotNull(vm.ErrorMessage);
        Xunit.Assert.DoesNotContain("secret", vm.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        repository.Read = null; await vm.LoadAsync();
        var pending = new TaskCompletionSource<IReadOnlyList<CartLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.Read = _ => pending.Task;
        var old = vm.LoadAsync();
        vm.CancelPendingLoad();
        Xunit.Assert.False(vm.IsBusy);
        repository.Read = null;
        var latest = vm.LoadAsync();
        pending.SetResult([]);
        await old; await latest;
        Xunit.Assert.Single(vm.Lines); Xunit.Assert.False(vm.IsBusy);
        repository.Write = _ => Task.FromException(new TestDbException());
        await vm.IncreaseCommand.ExecuteAsync(vm.Lines[0]);
        Xunit.Assert.False(vm.IsWriting); Xunit.Assert.NotNull(vm.ErrorMessage);
        Xunit.Assert.DoesNotContain("secret", vm.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Xunit.Fact]
    public async Task TotalsUseLongForQuantitiesAndOldSessionCannotApplyReadResults()
    {
        var repository = new CartTestRepository();
        repository.Rows.Clear();
        repository.Rows.AddRange([new(1, 1, "A", 1m, int.MaxValue, int.MaxValue, true, null),
            new(2, 2, "B", 1m, int.MaxValue, int.MaxValue, true, null)]);
        var (session, navigation) = ShoppingLoadingTests.CreateSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        using var vm = new CartViewModel(new CartService(repository, session), navigation, session);
        await vm.LoadAsync();
        Xunit.Assert.Equal(2L * int.MaxValue, vm.ItemCount); Xunit.Assert.False(vm.IncreaseCommand.CanExecute(vm.Lines[0]));
        var pending = new TaskCompletionSource<IReadOnlyList<CartLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.Read = _ => pending.Task;
        var loading = vm.LoadAsync();
        session.Clear(); navigation.ResetToLogin();
        pending.SetResult([]); await loading;
        Xunit.Assert.Equal(2, vm.Lines.Count); // Kết quả rỗng từ phiên cũ bị bỏ qua.
    }

    private sealed class Detail : IProductDetailDialogService { public int? Show(ShoppingProduct product) => null; }
    private sealed class TestDbException : DbException { public TestDbException() : base("secret connection details") { } }
}
