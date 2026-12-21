namespace Supermarket.Core.Models;

public sealed class Product
{
    public int ProductId { get; set; }
    public int CategoryId { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public decimal? CostPrice { get; set; }
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; }
    public byte[]? ImageData { get; set; }
}
