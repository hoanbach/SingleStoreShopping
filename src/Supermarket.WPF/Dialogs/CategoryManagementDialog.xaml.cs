using System.Windows;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.WPF.Dialogs;

public partial class CategoryManagementDialog : Window
{
    public CategoryManagementDialog(CategoryManagementViewModel viewModel)
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
