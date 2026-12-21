using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;

namespace Supermarket.Core.Services;

public sealed class ProductService
{
    public const int MaxImageBytes = 5 * 1024 * 1024;
    private const decimal MaxSqlMoney = 9999999999999999.99m;

    private readonly IProductRepository _products;
    private readonly IUserSession _session;

    public ProductService(IProductRepository products, IUserSession session)
    {
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search = null,
        int? categoryId = null, ProductStockFilter stockFilter = ProductStockFilter.All,
        CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        if (categoryId is <= 0) throw new ArgumentOutOfRangeException(nameof(categoryId));
        if (!Enum.IsDefined(stockFilter)) throw new ArgumentOutOfRangeException(nameof(stockFilter));
        if (search?.Length > 150) throw new ArgumentException("Từ khóa tìm kiếm tối đa 150 ký tự.", nameof(search));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.GetAllAsync(search?.Trim(), categoryId, stockFilter, cancellationToken);
    }

    public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(productId, nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.GetByIdAsync(productId, cancellationToken);
    }

    public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateProduct(product, isNew: true);
        cancellationToken.ThrowIfCancellationRequested();
        return _products.AddAsync(product, cancellationToken);
    }

    public Task<bool> UpdateAsync(Product product, int expectedStockQuantity,
        CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateProduct(product, isNew: false);
        ValidateId(product.ProductId, nameof(product.ProductId));
        if (expectedStockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(expectedStockQuantity));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.UpdateAsync(product, expectedStockQuantity, cancellationToken);
    }

    public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity,
        CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(productId, nameof(productId));
        if (expectedStockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(expectedStockQuantity));
        if (newQuantity < 0) throw new ArgumentOutOfRangeException(nameof(newQuantity));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.SetStockAsync(productId, expectedStockQuantity, newQuantity, cancellationToken);
    }

    public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(productId, nameof(productId));
        if (delta == 0) throw new ArgumentOutOfRangeException(nameof(delta), "Mức điều chỉnh phải khác 0.");
        cancellationToken.ThrowIfCancellationRequested();
        return _products.AdjustStockAsync(productId, delta, cancellationToken);
    }

    public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(productId, nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.DiscontinueAsync(productId, cancellationToken);
    }

    private void EnsureAdmin()
    {
        if (_session.CurrentUser?.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("Chỉ Admin được quản lý sản phẩm.");
    }

    private static void ValidateId(int id, string name)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateProduct(Product product, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (product.CategoryId <= 0) throw new ArgumentOutOfRangeException(nameof(product.CategoryId));
        if (string.IsNullOrWhiteSpace(product.Name) || product.Name.Trim().Length > 150)
            throw new ArgumentException("Tên sản phẩm phải có từ 1 đến 150 ký tự.", nameof(product));
        if (product.Price < 0 || product.Price > MaxSqlMoney || decimal.Round(product.Price, 2) != product.Price)
            throw new ArgumentOutOfRangeException(nameof(product.Price), "Giá bán phải không âm và có tối đa 2 chữ số thập phân.");
        if (isNew && product.CostPrice is null)
            throw new ArgumentException("Sản phẩm mới cần giá nhập.", nameof(product));
        if (product.CostPrice is { } cost &&
            (cost < 0 || cost > MaxSqlMoney || decimal.Round(cost, 2) != cost))
            throw new ArgumentOutOfRangeException(nameof(product.CostPrice), "Giá nhập phải không âm và có tối đa 2 chữ số thập phân.");
        if (product.StockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(product.StockQuantity));
        if (product.ImageData?.Length > MaxImageBytes)
            throw new ArgumentException("Ảnh sản phẩm vượt quá 5 MB.", nameof(product));
        product.Name = product.Name.Trim();
    }
}
