using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;

namespace Supermarket.Core.Interfaces;

public interface IOrderRepository
{
    Task<OrderReceipt> PlaceAsync(int userId, CheckoutQuote quote, Action<int> identityKnown,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderSummary>> ListForCustomerAsync(int userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderSummary>> ListForAdminAsync(int adminId, CancellationToken cancellationToken = default);
    Task<OrderReceipt?> FindForAdminAsync(int adminId, int orderId, CancellationToken cancellationToken = default);
    Task<bool> AdvanceStatusAsync(int adminId, int orderId, OrderStatus expectedStatus, CancellationToken cancellationToken = default);
    Task<OrderReceipt?> FindAsync(int orderId, int userId, CancellationToken cancellationToken = default,
        bool includeImages = false);
}
