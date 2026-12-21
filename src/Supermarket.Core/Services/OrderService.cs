using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;

namespace Supermarket.Core.Services;

public sealed class OrderService(IOrderRepository orders, IUserSession session)
{
    public async Task<IReadOnlyList<OrderSummary>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var admin = RequireAdmin();
        cancellationToken.ThrowIfCancellationRequested();
        var result = await orders.ListForAdminAsync(admin.UserId, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureSameSession(admin);
        return result;
    }

    public async Task<OrderReceipt?> GetByIdAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var admin = RequireAdmin();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(orderId);
        cancellationToken.ThrowIfCancellationRequested();
        var result = await orders.FindForAdminAsync(admin.UserId, orderId, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureSameSession(admin);
        return result;
    }

    public async Task<bool> AdvanceStatusAsync(int orderId, OrderStatus expectedStatus, CancellationToken cancellationToken = default)
    {
        var admin = RequireAdmin();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(orderId);
        _ = NextStatus(expectedStatus);
        cancellationToken.ThrowIfCancellationRequested();
        var updated = await orders.AdvanceStatusAsync(admin.UserId, orderId, expectedStatus, cancellationToken).ConfigureAwait(false);
        EnsureSameSession(admin);
        return updated;
    }

    public static OrderStatus NextStatus(OrderStatus status) => status switch
    {
        OrderStatus.Pending => OrderStatus.Confirmed,
        OrderStatus.Confirmed => OrderStatus.Completed,
        OrderStatus.Completed => throw new InvalidOperationException("Đơn đã hoàn tất."),
        _ => throw new ArgumentOutOfRangeException(nameof(status), "Trạng thái đơn không hợp lệ.")
    };

    private SessionUser RequireAdmin() => session.CurrentUser is { Role: UserRole.Admin } admin
        ? admin : throw new UnauthorizedAccessException("Chỉ Admin được quản lý đơn hàng.");

    private void EnsureSameSession(SessionUser admin)
    {
        if (!ReferenceEquals(admin, session.CurrentUser))
            throw new UnauthorizedAccessException("Phiên đăng nhập đã thay đổi.");
    }
}
