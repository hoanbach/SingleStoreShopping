using Supermarket.Core.DTOs;

namespace Supermarket.WPF.Navigation;

public interface ICheckoutDialogService
{
    OrderReceipt? Show();
}
