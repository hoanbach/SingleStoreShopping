using Supermarket.Core.Models;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.WPF.Navigation;

public interface ICatalogDialogService
{
    Product? ShowProductForm(ProductFormViewModel viewModel);
    void ShowCategoryManager(CategoryManagementViewModel viewModel);
}
