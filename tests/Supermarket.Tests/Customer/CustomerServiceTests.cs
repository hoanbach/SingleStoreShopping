using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;

namespace Supermarket.Tests.Customer;

#pragma warning disable xUnit1051 // Fake repository trả ngay; test không chờ I/O, riêng token hủy được truyền tường minh.

public sealed class CustomerServiceTests
{
    [Xunit.Fact]
    public async Task CartUsesOnlyCurrentCustomerIdAndRejectsAdmin()
    {
        var session = new UserSession();
        var repository = new FakeCart();
        var service = new CartService(repository, session);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetLinesAsync());
        session.SetUser(new SessionUser(3, "admin", "Admin", UserRole.Admin));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AddAsync(4));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetQuantityAsync(7, 3, 2));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RemoveAsync(7, 2));
        session.Clear();
        session.SetUser(new SessionUser(12, "customer", "Customer", UserRole.Customer));
        await service.AddAsync(4, 2);
        Xunit.Assert.Equal((12, 4, 2), repository.LastAdd);
        await service.SetQuantityAsync(7, 3, 2);
        Xunit.Assert.Equal((12, 7, 3), repository.LastSet);
        await service.RemoveAsync(7, 3);
        Xunit.Assert.Equal((12, 7), repository.LastRemove);
    }

    [Xunit.Fact]
    public async Task CartRejectsInvalidQuantityAndCancellationBeforeRepository()
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(8, "customer", "Customer", UserRole.Customer));
        var repository = new FakeCart();
        var service = new CartService(repository, session);
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddAsync(1, 0));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SetQuantityAsync(1, -1, 1));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RemoveAsync(0, 1));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SetQuantityAsync(1, 1, 0));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RemoveAsync(1, 0));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Xunit.Assert.ThrowsAsync<OperationCanceledException>(() => service.GetLinesAsync(canceled.Token));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    public async Task CustomerCatalogFiltersByRoleAndNeverExposesCostPrice()
    {
        var session = new UserSession();
        var products = new FakeProducts();
        var service = new CustomerCatalogService(products, new FakeCategories(), session);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SearchAsync(null, null));
        session.SetUser(new SessionUser(2, "customer", "Customer", UserRole.Customer));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync(null, 0));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() => service.SearchAsync(new string('x', 151), null));
        var rows = await service.SearchAsync("  Cam  ", 5);
        Xunit.Assert.Equal(("Cam", 5), products.LastQuery);
        Xunit.Assert.Single(rows);
        Xunit.Assert.DoesNotContain(typeof(ShoppingProduct).GetProperties(), p => p.Name == "CostPrice");
    }

    private sealed class FakeCart : ICartRepository
    {
        public int Calls { get; private set; }
        public (int UserId, int ProductId, int Quantity) LastAdd { get; private set; }
        public (int UserId, int CartItemId, int Quantity) LastSet { get; private set; }
        public (int UserId, int CartItemId) LastRemove { get; private set; }
        public Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult<IReadOnlyList<CartLine>>([]); }
        public Task AddAsync(int userId, int productId, int quantity, CancellationToken cancellationToken = default) { Calls++; LastAdd = (userId, productId, quantity); return Task.CompletedTask; }
        public Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity, CancellationToken cancellationToken = default) { Calls++; LastSet = (userId, cartItemId, quantity); return Task.CompletedTask; }
        public Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default) { Calls++; LastRemove = (userId, cartItemId); return Task.CompletedTask; }
    }

    private sealed class FakeProducts : IProductRepository
    {
        public (string? Search, int? Category) LastQuery { get; private set; }
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId, CancellationToken cancellationToken = default)
        {
            LastQuery = (search, categoryId);
            return Task.FromResult<IReadOnlyList<ShoppingProduct>>([new ShoppingProduct(1, 5, "Trái cây", "Cam", 10000m, 2, null)]);
        }
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId, ProductStockFilter stockFilter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeCategories : ICategoryRepository
    {
        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Category>>([]);
        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
