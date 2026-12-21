using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;

namespace Supermarket.Core.Services;

public sealed class CartService
{
    private readonly ICartRepository _cart;
    private readonly IUserSession _session;
    private readonly SemaphoreSlim _operations = new(1, 1);

    public CartService(ICartRepository cart, IUserSession session)
    {
        _cart = cart;
        _session = session;
    }

    public async Task<IReadOnlyList<CartLine>> GetLinesAsync(CancellationToken cancellationToken = default)
    {
        var userId = RequireCustomerId();
        cancellationToken.ThrowIfCancellationRequested();
        // Mini-cart vừa mở phải chờ thao tác ghi của cùng ứng dụng hoàn tất trước khi đọc SQL.
        await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await _cart.GetLinesAsync(userId, cancellationToken).ConfigureAwait(false); }
        finally { _operations.Release(); }
    }

    public Task AddAsync(int productId, int quantity = 1, CancellationToken cancellationToken = default)
    {
        var userId = RequireCustomerId();
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        cancellationToken.ThrowIfCancellationRequested();
        return ExecuteWriteAsync(() => _cart.AddAsync(userId, productId, quantity, cancellationToken), cancellationToken);
    }

    public Task SetQuantityAsync(int cartItemId, int quantity, int expectedQuantity, CancellationToken cancellationToken = default)
    {
        var userId = RequireCustomerId();
        if (cartItemId <= 0) throw new ArgumentOutOfRangeException(nameof(cartItemId));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        cancellationToken.ThrowIfCancellationRequested();
        if (expectedQuantity <= 0) throw new ArgumentOutOfRangeException(nameof(expectedQuantity));
        return ExecuteWriteAsync(() => _cart.SetQuantityAsync(userId, cartItemId, quantity, expectedQuantity, cancellationToken), cancellationToken);
    }

    public Task RemoveAsync(int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default)
    {
        var userId = RequireCustomerId();
        if (cartItemId <= 0) throw new ArgumentOutOfRangeException(nameof(cartItemId));
        cancellationToken.ThrowIfCancellationRequested();
        if (expectedQuantity <= 0) throw new ArgumentOutOfRangeException(nameof(expectedQuantity));
        return ExecuteWriteAsync(() => _cart.RemoveAsync(userId, cartItemId, expectedQuantity, cancellationToken), cancellationToken);
    }

    private async Task ExecuteWriteAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await action().ConfigureAwait(false); }
        finally { _operations.Release(); }
    }

    internal async Task<T> WithCartLockAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await action().ConfigureAwait(false); }
        finally { _operations.Release(); }
    }

    private int RequireCustomerId()
    {
        var user = _session.CurrentUser;
        if (user?.Role != UserRole.Customer || user.UserId <= 0)
            throw new UnauthorizedAccessException("Chỉ Customer được thao tác giỏ hàng.");
        return user.UserId;
    }
}
