using Supermarket.Core.Enums;

namespace Supermarket.Core.Models;

public sealed class Order
{
    public int OrderId { get; set; }
    public int UserId { get; set; }
    // DATETIME2(0) không lưu múi giờ; không tự chuyển sang UTC khi ánh xạ.
    public DateTime OrderDate { get; set; }
    public decimal TotalAmount { get; set; }
    public OrderStatus Status { get; set; }
    // DDL hiện chỉ cho phép Paid; không suy diễn thêm trạng thái thanh toán.
    public required string PaymentStatus { get; set; }
}
