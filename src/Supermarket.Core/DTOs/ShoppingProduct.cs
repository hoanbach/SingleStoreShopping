namespace Supermarket.Core.DTOs;

// Chỉ đưa dữ liệu được phép hiển thị cho Customer ra khỏi tầng Core.
public sealed record ShoppingProduct(int ProductId, int CategoryId, string CategoryName,
    string Name, decimal Price, int StockQuantity, byte[]? ImageData)
{
    public bool CanAddToCart => StockQuantity > 0;
}
