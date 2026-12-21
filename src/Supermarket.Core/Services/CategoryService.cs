using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;

namespace Supermarket.Core.Services;

public sealed class CategoryService
{
    private readonly ICategoryRepository _categories;
    private readonly IUserSession _session;

    public CategoryService(ICategoryRepository categories, IUserSession session)
    {
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        return _categories.GetAllAsync(cancellationToken);
    }

    public Task<int> AddAsync(string name, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        name = ValidateName(name);
        cancellationToken.ThrowIfCancellationRequested();
        return _categories.AddAsync(name, cancellationToken);
    }

    public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(categoryId);
        name = ValidateName(name);
        cancellationToken.ThrowIfCancellationRequested();
        return _categories.RenameAsync(categoryId, name, cancellationToken);
    }

    public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default)
    {
        EnsureAdmin();
        ValidateId(categoryId);
        cancellationToken.ThrowIfCancellationRequested();
        return _categories.DeleteIfUnusedAsync(categoryId, cancellationToken);
    }

    private void EnsureAdmin()
    {
        if (_session.CurrentUser?.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("Chỉ Admin được quản lý danh mục.");
    }

    private static void ValidateId(int id)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
    }

    private static string ValidateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length is < 1 or > 100)
            throw new ArgumentException("Tên danh mục phải có từ 1 đến 100 ký tự.", nameof(name));
        return name;
    }
}
