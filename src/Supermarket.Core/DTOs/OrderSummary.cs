using Supermarket.Core.Enums;

namespace Supermarket.Core.DTOs;

public sealed record OrderSummary(int OrderId, DateTime OrderDate, decimal TotalAmount, OrderStatus Status, int LineCount)
{
    public string? CustomerName { get; init; }
}
