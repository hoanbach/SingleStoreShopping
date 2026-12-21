namespace Supermarket.Core.DTOs;

// Danh sách chỉ cần biết có ảnh; byte[] ảnh được tải riêng khi mở chi tiết/sửa.
public sealed record ProductListItem(
    int ProductId,
    int CategoryId,
    string CategoryName,
    string Name,
    decimal Price,
    decimal? CostPrice,
    int StockQuantity,
    bool IsActive,
    bool HasImage)
{
    public string StockStatus => !IsActive ? "Ngừng bán" : StockQuantity switch
    {
        0 => "Hết hàng",
        <= 4 => "Sắp hết",
        _ => "Còn hàng"
    };
}
