using Supermarket.Core.DTOs;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;

namespace Supermarket.Tests.Customer;

internal sealed class CartTestRepository : ICartRepository
{
    public List<CartLine> Rows { get; } = [new(1, 1, "Cà rốt", 15000m, 2, 5, true, null)];
    public Func<CancellationToken, Task<IReadOnlyList<CartLine>>>? Read { get; set; }
    public Func<CancellationToken, Task>? Write { get; set; }
    public bool IgnoreWriteCancellation { get; set; }
    public int WriteCalls { get; private set; }
    public int ReadCalls { get; private set; }
    public int LastExpected { get; private set; }

    public Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default)
    {
        ReadCalls++;
        return Read?.Invoke(cancellationToken) ?? Task.FromResult<IReadOnlyList<CartLine>>(userId == 2 ? Rows.ToArray() : []);
    }

    public async Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity, CancellationToken cancellationToken = default)
    {
        WriteCalls++; LastExpected = expectedQuantity;
        if (Write is not null) await Write(cancellationToken);
        if (!IgnoreWriteCancellation) cancellationToken.ThrowIfCancellationRequested();
        var row = Rows.SingleOrDefault(r => r.CartItemId == cartItemId);
        if (userId != 2 || row is null || row.Quantity != expectedQuantity || !row.IsActive || quantity > row.StockQuantity)
            throw new CartUpdateException("Giỏ hàng hoặc tồn kho đã thay đổi.");
        Rows[Rows.IndexOf(row)] = row with { Quantity = quantity };
    }

    public async Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default)
    {
        WriteCalls++; LastExpected = expectedQuantity;
        if (Write is not null) await Write(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var row = Rows.SingleOrDefault(r => r.CartItemId == cartItemId);
        if (userId != 2 || row is null || row.Quantity != expectedQuantity) throw new CartUpdateException("Giỏ hàng đã thay đổi.");
        Rows.Remove(row);
    }

    public Task AddAsync(int userId, int productId, int quantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
