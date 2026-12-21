namespace Supermarket.Core.Models;

public sealed class OrderItem
{
    public int OrderItemId { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    // Giữ tên lúc mua để lịch sử không đổi khi Admin sửa sản phẩm.
    public required string ProductNameSnapshot { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}
