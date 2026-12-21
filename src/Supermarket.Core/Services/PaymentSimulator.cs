using Supermarket.Core.Interfaces;

namespace Supermarket.Core.Services;

// Demo mặc định thành công, không xử lý tiền thật; test thay simulator để kiểm tra nhánh thất bại.
public sealed class PaymentSimulator : IPaymentSimulator
{
    public Task<bool> PayAsync(decimal amount, CancellationToken cancellationToken = default)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(true);
    }
}
