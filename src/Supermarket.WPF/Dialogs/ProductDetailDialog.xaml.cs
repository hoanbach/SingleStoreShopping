using System.Windows;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.Dialogs;

public partial class ProductDetailDialog : Window
{
    public ProductDetailDialog(ProductDetailViewModel viewModel)
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
    }

    private void Add_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
