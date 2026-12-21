using Supermarket.Core.DTOs;

namespace Supermarket.WPF.Navigation;

public interface IProductDetailDialogService
{
    int? Show(ShoppingProduct product);
}
