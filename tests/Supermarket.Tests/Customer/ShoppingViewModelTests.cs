using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.Tests.Customer;

#pragma warning disable xUnit1051 // Fake I/O trong test hoàn tất tức thì, riêng cancellation được kiểm tra qua ViewModel.

public sealed class ShoppingViewModelTests
{
    [Xunit.Fact]
    public async Task OldSearchResultCannotReplaceNewerFilteredResult()
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(8, "customer", "Customer", UserRole.Customer));
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        var products = new Products();
        var catalog = new CustomerCatalogService(products, new Categories(), session);
        var cart = new CartService(new Cart(), session);
        using var vm = new ShoppingViewModel(catalog, cart, new DetailDialog(), navigation, session);

        vm.SearchText = "cũ";
        var first = vm.LoadAsync();
        await products.FirstStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        vm.SearchText = "mới";
        await vm.LoadAsync();
        Xunit.Assert.Equal("Sản phẩm mới", Xunit.Assert.Single(vm.Products).Name);
        Xunit.Assert.Equal("Cam", Xunit.Assert.Single(vm.CartPreviewLines).ProductName);
        Xunit.Assert.Equal(2, vm.CartItemCount);
        Xunit.Assert.Equal(30000m, vm.CartTotal);
        products.CompleteOld();
        await first;
        Xunit.Assert.Equal("Sản phẩm mới", Xunit.Assert.Single(vm.Products).Name);

        vm.SearchText = new string('a', 151);
        await vm.LoadAsync();
        Xunit.Assert.Empty(vm.Products);
        Xunit.Assert.Contains("150", vm.ErrorMessage);
    }

    private sealed class Products : IProductRepository
    {
        private readonly TaskCompletionSource<IReadOnlyList<ShoppingProduct>> _old =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FirstStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
            CancellationToken cancellationToken = default)
        {
            if (search == "cũ") { FirstStarted.TrySetResult(); return _old.Task; }
            return Task.FromResult<IReadOnlyList<ShoppingProduct>>(
                [new ShoppingProduct(2, 1, "Rau củ", "Sản phẩm mới", 10000m, 2, null)]);
        }
        public void CompleteOld() => _old.TrySetResult([new ShoppingProduct(1, 1, "Rau củ", "Sản phẩm cũ", 10000m, 2, null)]);
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId, ProductStockFilter stockFilter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Categories : ICategoryRepository
    {
        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Category>>([]);
        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Cart : ICartRepository
    {
        public Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CartLine>>([new CartLine(1, 7, "Cam", 15000m, 2, 5, true, null)]);
        public Task AddAsync(int userId, int productId, int quantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class DetailDialog : IProductDetailDialogService
    {
        public int? Show(ShoppingProduct product) => null;
    }
}
