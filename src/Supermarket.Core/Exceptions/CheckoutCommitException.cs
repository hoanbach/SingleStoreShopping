namespace Supermarket.Core.Exceptions;

// Chỉ phát sinh khi COMMIT đã bắt đầu; caller phải đối soát OrderId, không phát lại INSERT.
public sealed class CheckoutCommitException : Exception
{
    public int OrderId { get; }
    public CheckoutCommitException(int orderId, Exception inner)
        : base("Chưa xác định được kết quả COMMIT. Cần kiểm tra đơn đã cấp mã.", inner) => OrderId = orderId;
}
