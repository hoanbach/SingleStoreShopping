using Supermarket.Core.DTOs;

namespace Supermarket.Core.Interfaces;

public interface ICartRepository
{
    Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default);
    Task AddAsync(int userId, int productId, int quantity, CancellationToken cancellationToken = default);
    Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity,
        CancellationToken cancellationToken = default);
    Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default);
}
