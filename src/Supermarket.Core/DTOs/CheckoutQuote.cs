namespace Supermarket.Core.DTOs;

public sealed record CheckoutQuote(Guid RequestId, SessionUser Customer, IReadOnlyList<CartLine> Lines)
{
    public decimal Total => Lines.Sum(line => line.LineTotal);
    public long ItemCount => Lines.Sum(line => (long)line.Quantity);
    public bool CanOrder => Lines.Count > 0 && Lines.All(line => line.Quantity > 0 && line.IsAvailable);
}
