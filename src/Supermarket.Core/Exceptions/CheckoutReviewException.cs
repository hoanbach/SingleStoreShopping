namespace Supermarket.Core.Exceptions;

public sealed class CheckoutReviewException : InvalidOperationException
{
    public CheckoutReviewException(string message) : base(message) { }
}
