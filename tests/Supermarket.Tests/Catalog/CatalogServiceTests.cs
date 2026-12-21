using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;

namespace Supermarket.Tests.Catalog;

public sealed class CatalogServiceTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ProductChangesRequireAdmin()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Customer));

        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.AddAsync(ValidProduct(), Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.AdjustStockAsync(1, 2, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CatalogReadRequiresSession()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, new UserSession());

        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GetAllAsync(cancellationToken: Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ProductCreationTrimsNameAndAllowsSaleBelowCost()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));
        var product = ValidProduct();
        product.Name = "  Cam  ";
        product.Price = 8m;
        product.CostPrice = 10m;

        var id = await service.AddAsync(product, Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(42, id);
        Xunit.Assert.Equal("Cam", product.Name);
        Xunit.Assert.Equal(1, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task LegacyProductMayKeepUnknownCostUntilAdminSetsIt()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));
        var product = ValidProduct();
        product.ProductId = 7;
        product.CostPrice = null;

        Xunit.Assert.True(await service.UpdateAsync(product, 3, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(1, repository.Calls);
        Xunit.Assert.Equal(3, repository.ExpectedStock);
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddAsync(product, Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("-1", "2")]
    [Xunit.InlineData("1.234", "2")]
    [Xunit.InlineData("1", "-2")]
    [Xunit.InlineData("1", "2.345")]
    public async Task InvalidPriceOrCostNeverReachesRepository(string priceValue, string costValue)
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));
        var product = ValidProduct();
        product.Price = decimal.Parse(priceValue, System.Globalization.CultureInfo.InvariantCulture);
        product.CostPrice = decimal.Parse(costValue, System.Globalization.CultureInfo.InvariantCulture);

        await Xunit.Assert.ThrowsAnyAsync<ArgumentException>(() =>
            service.AddAsync(product, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task OversizedImageAndNegativeStockAreRejected()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));
        var image = ValidProduct();
        image.ImageData = new byte[ProductService.MaxImageBytes + 1];
        var stock = ValidProduct();
        stock.StockQuantity = -1;

        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddAsync(image, Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.AddAsync(stock, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task SearchAndStockFilterAreForwardedWithoutBlob()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));

        var rows = await service.GetAllAsync("  táo %  ", 2, ProductStockFilter.LowStock,
            Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Empty(rows);
        Xunit.Assert.Equal("táo %", repository.Search);
        Xunit.Assert.Equal(2, repository.CategoryId);
        Xunit.Assert.Equal(ProductStockFilter.LowStock, repository.StockFilter);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task InvalidFilterOrPreCanceledRequestCannotQuery()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.GetAllAsync(stockFilter: (ProductStockFilter)99,
                cancellationToken: Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetAllAsync(cancellationToken: cancellation.Token));
        Xunit.Assert.Equal(0, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task StockOperationsKeepExpectedQuantityAndDeltaDistinct()
    {
        var repository = new FakeProducts();
        var service = new ProductService(repository, Session(UserRole.Admin));

        Xunit.Assert.True(await service.SetStockAsync(7, 3, 10, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.True(await service.AdjustStockAsync(7, -2, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal((7, 3, 10), repository.AbsoluteChange);
        Xunit.Assert.Equal((7, -2), repository.DeltaChange);
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.SetStockAsync(7, 3, -1, Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.AdjustStockAsync(7, 0, Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CategoryServiceTrimsNameAndRequiresAdmin()
    {
        var repository = new FakeCategories();
        var admin = new CategoryService(repository, Session(UserRole.Admin));
        var customer = new CategoryService(repository, Session(UserRole.Customer));

        Xunit.Assert.Equal(12, await admin.AddAsync("  Rau củ  ", Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal("Rau củ", repository.Name);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            customer.DeleteIfUnusedAsync(1, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(1, repository.Calls);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CategoryDeleteReturnsRepositoryConflictWithoutRetrying()
    {
        var repository = new FakeCategories { DeleteResult = false };
        var service = new CategoryService(repository, Session(UserRole.Admin));

        Xunit.Assert.False(await service.DeleteIfUnusedAsync(1, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(1, repository.Calls);
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddAsync(" ", Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.DeleteIfUnusedAsync(0, Xunit.TestContext.Current.CancellationToken));
    }

    private static UserSession Session(UserRole role)
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(1, "sample", "Sample", role));
        return session;
    }

    private static Product ValidProduct() => new()
    {
        ProductId = 0,
        CategoryId = 1,
        Name = "Cam",
        Price = 12m,
        CostPrice = 10m,
        StockQuantity = 3,
        IsActive = true
    };

    private sealed class FakeProducts : IProductRepository
    {
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public int Calls { get; private set; }
        public string? Search { get; private set; }
        public int? CategoryId { get; private set; }
        public ProductStockFilter StockFilter { get; private set; }
        public int ExpectedStock { get; private set; }
        public (int ProductId, int Expected, int New) AbsoluteChange { get; private set; }
        public (int ProductId, int Delta) DeltaChange { get; private set; }

        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
            ProductStockFilter stockFilter, CancellationToken cancellationToken = default)
        {
            Calls++;
            Search = search;
            CategoryId = categoryId;
            StockFilter = stockFilter;
            return Task.FromResult<IReadOnlyList<ProductListItem>>([]);
        }

        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<Product?>(null);
        }

        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(42);
        }

        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            ExpectedStock = expectedStockQuantity;
            return Task.FromResult(true);
        }

        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            AbsoluteChange = (productId, expectedStockQuantity, newQuantity);
            return Task.FromResult(true);
        }

        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default)
        {
            Calls++;
            DeltaChange = (productId, delta);
            return Task.FromResult(true);
        }

        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeCategories : ICategoryRepository
    {
        public int Calls { get; private set; }
        public string? Name { get; private set; }
        public bool DeleteResult { get; init; } = true;

        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<Category>>([]);
        }

        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default)
        {
            Calls++;
            Name = name;
            return Task.FromResult(12);
        }

        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default)
        {
            Calls++;
            Name = name;
            return Task.FromResult(true);
        }

        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(DeleteResult);
        }
    }
}
