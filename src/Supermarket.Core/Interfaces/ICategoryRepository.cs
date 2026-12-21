using Supermarket.Core.Models;

namespace Supermarket.Core.Interfaces;

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<int> AddAsync(string name, CancellationToken cancellationToken = default);
    Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default);
    Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default);
}
