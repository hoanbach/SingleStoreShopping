using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Models;

namespace Supermarket.Core.Interfaces;

public interface IProductRepository
{
    Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
        ProductStockFilter stockFilter, CancellationToken cancellationToken = default);
    Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
        CancellationToken cancellationToken = default);
    Task<ShoppingProduct?> GetShoppingDetailAsync(int productId, CancellationToken cancellationToken = default);
    Task<int> AddAsync(Product product, CancellationToken cancellationToken = default);
    Task<bool> UpdateAsync(Product product, int expectedStockQuantity,
        CancellationToken cancellationToken = default);
    Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity,
        CancellationToken cancellationToken = default);
    Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default);
    Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default);
}
