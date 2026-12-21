namespace Supermarket.Core.DTOs;

public sealed record CartLine(int CartItemId, int ProductId, string ProductName,
    decimal UnitPrice, int Quantity, int StockQuantity, bool IsActive, byte[]? ImageData)
{
    public decimal LineTotal => UnitPrice * Quantity;
    public bool IsAvailable => IsActive && StockQuantity >= Quantity;
}
