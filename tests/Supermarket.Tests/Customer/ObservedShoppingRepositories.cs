using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;

namespace Supermarket.Tests.Customer;

// Chỉ dùng trong test để đếm I/O và điều khiển thứ tự trả kết quả, không log dữ liệu xác thực.
internal sealed class ObservedShoppingRepositories : IProductRepository, ICategoryRepository, ICartRepository
{
    public IProductRepository? ProductSource { get; init; }
    public ICategoryRepository? CategorySource { get; init; }
    public ICartRepository? CartSource { get; init; }
    public int ProductCalls { get; private set; }
    public int CategoryCalls { get; private set; }
    public int CartCalls { get; private set; }
    public int AddCalls { get; private set; }
    public int DelayMilliseconds { get; set; } = 10;
    public Func<string?, int?, CancellationToken, Task<IReadOnlyList<ShoppingProduct>>>? Query { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<CartLine>>>? CartQuery { get; set; }
    public List<(string? Search, int? CategoryId)> Queries { get; } = [];
    public IReadOnlyList<ShoppingProduct> Rows { get; set; } =
    [
        new(1, 1, "Rau củ", "Cà rốt", 15000m, 8, null),
        new(2, 2, "Trái cây", "Cam", 35000m, 0, [1, 2, 3]),
        new(3, 3, "Đồ khô", "Gạo", 30000m, 10, null)
    ];

    public async Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
        CancellationToken cancellationToken = default)
    {
        ProductCalls++;
        Queries.Add((search, categoryId));
        if (Query is not null) return await Query(search, categoryId, cancellationToken);
        if (ProductSource is not null) return await ProductSource.GetForShoppingAsync(search, categoryId, cancellationToken);
        await Task.Delay(DelayMilliseconds, cancellationToken);
        return Rows.Where(p => (categoryId is null || p.CategoryId == categoryId) &&
            (string.IsNullOrEmpty(search) || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        CategoryCalls++;
        if (CategoryCalls > 100) throw new InvalidOperationException("Dừng probe vì vòng lặp danh mục.");
        if (CategorySource is not null) return await CategorySource.GetAllAsync(cancellationToken);
        await Task.Delay(DelayMilliseconds, cancellationToken);
        return [new() { CategoryId = 1, Name = "Rau củ" }, new() { CategoryId = 2, Name = "Trái cây" },
            new() { CategoryId = 3, Name = "Đồ khô" }];
    }

    public async Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default)
    {
        CartCalls++;
        if (CartQuery is not null) return await CartQuery(cancellationToken);
        if (CartSource is not null) return await CartSource.GetLinesAsync(userId, cancellationToken);
        await Task.Delay(DelayMilliseconds, cancellationToken);
        return [];
    }

    public Task AddAsync(int userId, int productId, int quantity, CancellationToken cancellationToken = default)
    { AddCalls++; return Task.CompletedTask; }
    public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.SingleOrDefault(p => p.ProductId == productId));
    public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId, ProductStockFilter stockFilter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> AddAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
