namespace Supermarket.Core.Interfaces;

public interface IPaymentSimulator
{
    Task<bool> PayAsync(decimal amount, CancellationToken cancellationToken = default);
}
