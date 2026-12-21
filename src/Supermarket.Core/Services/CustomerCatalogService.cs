using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;

namespace Supermarket.Core.Services;

public sealed class CustomerCatalogService
{
    private readonly IProductRepository _products;
    private readonly ICategoryRepository _categories;
    private readonly IUserSession _session;

    public CustomerCatalogService(IProductRepository products, ICategoryRepository categories, IUserSession session)
    {
        _products = products;
        _categories = categories;
        _session = session;
    }

    public Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken cancellationToken = default)
    {
        EnsureCustomer();
        cancellationToken.ThrowIfCancellationRequested();
        return _categories.GetAllAsync(cancellationToken);
    }

    public Task<IReadOnlyList<ShoppingProduct>> SearchAsync(string? search, int? categoryId,
        CancellationToken cancellationToken = default)
    {
        EnsureCustomer();
        if (categoryId is <= 0) throw new ArgumentOutOfRangeException(nameof(categoryId));
        if (search?.Length > 150) throw new ArgumentException("Từ khóa tối đa 150 ký tự.", nameof(search));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.GetForShoppingAsync(search?.Trim(), categoryId, cancellationToken);
    }

    public Task<ShoppingProduct?> GetDetailAsync(int productId, CancellationToken cancellationToken = default)
    {
        EnsureCustomer();
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        return _products.GetShoppingDetailAsync(productId, cancellationToken);
    }

    private void EnsureCustomer()
    {
        if (_session.CurrentUser?.Role != UserRole.Customer)
            throw new UnauthorizedAccessException("Chỉ Customer được xem trang mua sắm.");
    }
}
