namespace Supermarket.Core.Exceptions;

public sealed class CartUpdateException : InvalidOperationException
{
    public CartUpdateException(string message) : base(message) { }
}
