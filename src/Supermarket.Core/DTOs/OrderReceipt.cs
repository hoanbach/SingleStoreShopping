using Supermarket.Core.Enums;

namespace Supermarket.Core.DTOs;

public sealed record OrderReceipt(int OrderId, int UserId, string CustomerName, DateTime OrderDate,
    decimal TotalAmount, OrderStatus Status, string PaymentStatus, IReadOnlyList<OrderReceiptLine> Lines);

public sealed record OrderReceiptLine(int ProductId, string ProductName, decimal UnitPrice, int Quantity)
{
    // Ảnh minh họa hiện tại của sản phẩm, không thuộc dữ liệu chốt lúc mua.
    public byte[]? ImageData { get; init; }
    public decimal LineTotal => UnitPrice * Quantity;
}
