using System.Data.Common;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;

namespace Supermarket.Core.Services;

public sealed class CheckoutService
{
    private readonly CartService _cart;
    private readonly IOrderRepository _orders;
    private readonly IPaymentSimulator _payment;
    private readonly IUserSession _session;
    private readonly SemaphoreSlim _confirmation = new(1, 1);
    private Attempt? _attempt;

    public CheckoutService(CartService cart, IOrderRepository orders, IPaymentSimulator payment, IUserSession session)
    { _cart = cart; _orders = orders; _payment = payment; _session = session; }

    public bool HasUnresolvedCommit => _attempt?.Result.Outcome == CheckoutOutcome.Unknown;

    public async Task<CheckoutQuote> GetQuoteAsync(CancellationToken cancellationToken = default)
    {
        var customer = RequireCustomer();
        var lines = await _cart.GetLinesAsync(cancellationToken).ConfigureAwait(false);
        if (!ReferenceEquals(customer, _session.CurrentUser)) throw new UnauthorizedAccessException("Phiên đã thay đổi.");
        return new CheckoutQuote(Guid.NewGuid(), customer, Array.AsReadOnly(lines.ToArray()));
    }

    public async Task<CheckoutResult> ConfirmAsync(CheckoutQuote quote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var customer = RequireCustomer();
        if (!ReferenceEquals(customer, quote.Customer)) throw new UnauthorizedAccessException("Giỏ xác nhận không thuộc phiên hiện tại.");
        var frozen = quote with { Lines = Array.AsReadOnly(quote.Lines.ToArray()) };
        await _confirmation.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!ReferenceEquals(customer, _session.CurrentUser)) throw new UnauthorizedAccessException("Phiên đã thay đổi.");
            if (_attempt is { } previous && previous.UserId != customer.UserId)
                throw new UnauthorizedAccessException("Không sử dụng lại Checkout của phiên khác.");
            if (_attempt is { } existing && (existing.RequestId == quote.RequestId || HasUnresolvedCommit))
                return HasUnresolvedCommit ? await ResolveAsync(existing, cancellationToken).ConfigureAwait(false) : existing.Result;
            ValidateQuote(frozen);
            var attempt = new Attempt(quote.RequestId, customer.UserId);
            _attempt = attempt;
            try
            {
                if (!await _payment.PayAsync(frozen.Total, cancellationToken).ConfigureAwait(false))
                    return attempt.Result = new(CheckoutOutcome.PaymentFailed, "Thanh toán mô phỏng thất bại. Giỏ hàng và tồn kho được giữ nguyên.");
                cancellationToken.ThrowIfCancellationRequested();
                var receipt = await _cart.WithCartLockAsync(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ReferenceEquals(customer, _session.CurrentUser)) throw new UnauthorizedAccessException("Phiên đã thay đổi.");
                    return _orders.PlaceAsync(customer.UserId, frozen, id => attempt.OrderId = id, cancellationToken);
                }, cancellationToken).ConfigureAwait(false);
                // Sau commit vẫn lưu kết quả kể cả UI đã hủy/đóng; không kiểm tra lại token để biến thành thất bại giả.
                return attempt.Result = new(CheckoutOutcome.Succeeded, "Đặt hàng thành công.", receipt);
            }
            catch (CheckoutReviewException error)
            { return attempt.Result = new(CheckoutOutcome.ReviewRequired, error.Message); }
            catch (CheckoutCommitException error)
            {
                attempt.OrderId = error.OrderId;
                attempt.Result = new(CheckoutOutcome.Unknown, $"Đang xác minh mã đơn #{attempt.OrderId}. Không đặt lại trong lúc chưa rõ kết quả.");
                // Đối soát độc lập với token UI đã hủy, chỉ đọc mã đơn đã nhận trước COMMIT.
                return await ResolveAsync(attempt, CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                attempt.Result = new(CheckoutOutcome.Failed, "Đã dừng trước khi gửi COMMIT. Hãy tải lại giỏ trước khi xác nhận mới.");
                throw;
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or ArgumentException or AggregateException)
            { return attempt.Result = new(CheckoutOutcome.Failed, "Chưa đặt được hàng. Hãy kiểm tra kết nối và tải lại thông tin trước khi xác nhận mới."); }
        }
        finally { _confirmation.Release(); }
    }

    public async Task<CheckoutResult> ResolvePendingAsync(CancellationToken cancellationToken = default)
    {
        var customer = RequireCustomer();
        await _confirmation.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!ReferenceEquals(customer, _session.CurrentUser)) throw new UnauthorizedAccessException("Phiên đã thay đổi.");
            if (_attempt is null || _attempt.UserId != customer.UserId) throw new InvalidOperationException("Không có yêu cầu cần xác minh của tài khoản này.");
            return HasUnresolvedCommit ? await ResolveAsync(_attempt, cancellationToken).ConfigureAwait(false) : _attempt.Result;
        }
        finally { _confirmation.Release(); }
    }

    public async Task<IReadOnlyList<OrderSummary>> GetOrderHistoryAsync(CancellationToken cancellationToken = default)
    {
        var customer = RequireCustomer();
        cancellationToken.ThrowIfCancellationRequested();
        var orders = await _orders.ListForCustomerAsync(customer.UserId, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(customer, _session.CurrentUser))
            throw new UnauthorizedAccessException("Phiên đã thay đổi.");
        return orders;
    }

    public Task<OrderReceipt?> FindOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var customer = RequireCustomer();
        if (orderId <= 0) throw new ArgumentOutOfRangeException(nameof(orderId));
        return _orders.FindAsync(orderId, customer.UserId, cancellationToken, includeImages: true);
    }

    private async Task<CheckoutResult> ResolveAsync(Attempt attempt, CancellationToken token)
    {
        try
        {
            var receipt = await _orders.FindAsync(attempt.OrderId, attempt.UserId, token).ConfigureAwait(false);
            if (receipt is not null && (receipt.UserId != attempt.UserId || receipt.OrderId != attempt.OrderId))
                throw new InvalidOperationException("Kết quả đối soát không thuộc yêu cầu đang kiểm tra.");
            return attempt.Result = receipt is not null
                ? new(CheckoutOutcome.Succeeded, "Đơn đã được tạo thành công và đã xác minh lại.", receipt)
                : new(CheckoutOutcome.Failed, $"Đã xác minh mã đơn #{attempt.OrderId} chưa được lưu. Hãy tải lại giỏ và xem lại trước khi xác nhận mới.");
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or ArgumentException)
        { return attempt.Result = new(CheckoutOutcome.Unknown, $"Chưa kết nối được để xác minh mã đơn #{attempt.OrderId}. Chỉ dùng Kiểm tra kết quả; không gửi lại yêu cầu đặt hàng."); }
    }

    private SessionUser RequireCustomer() => _session.CurrentUser is { Role: UserRole.Customer } user
        ? user : throw new UnauthorizedAccessException("Chỉ Customer được đặt và xem đơn của mình.");

    internal static void ValidateQuote(CheckoutQuote quote)
    {
        if (quote.RequestId == Guid.Empty || !quote.CanOrder || quote.Lines.Any(l => l.CartItemId <= 0 || l.ProductId <= 0 ||
            l.UnitPrice < 0 || decimal.Round(l.UnitPrice, 2) != l.UnitPrice) ||
            quote.Lines.Select(l => l.CartItemId).Distinct().Count() != quote.Lines.Count ||
            quote.Lines.Select(l => l.ProductId).Distinct().Count() != quote.Lines.Count)
            throw new CheckoutReviewException("Giỏ hàng rỗng hoặc có sản phẩm không đủ điều kiện. Vui lòng kiểm tra lại giỏ.");
        try
        {
            if (quote.Total > 9999999999999999.99m) throw new CheckoutReviewException("Tổng đơn vượt giới hạn lưu trữ. Vui lòng giảm số lượng.");
        }
        catch (OverflowException) { throw new CheckoutReviewException("Tổng đơn vượt giới hạn lưu trữ."); }
    }

    private sealed class Attempt(Guid requestId, int userId)
    {
        public Guid RequestId { get; } = requestId;
        public int UserId { get; } = userId;
        public int OrderId { get; set; }
        public CheckoutResult Result { get; set; } = new(CheckoutOutcome.Failed, "Yêu cầu đã kết thúc. Hãy tải lại thông tin trước khi xác nhận mới.");
    }
}
