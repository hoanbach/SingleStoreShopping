using System.Windows.Controls;
using System.Windows.Input;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.Views.Customer;

public partial class CartView : UserControl
{
    public CartView() => InitializeComponent();

    private void Quantity_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { CommitQuantity(sender); e.Handled = true; }
        if (e.Key == Key.Escape && sender is TextBox { DataContext: CartItemViewModel row })
        { row.ResetQuantity(); e.Handled = true; }
    }

    private void Quantity_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitQuantity(sender);

    private void CommitQuantity(object sender)
    {
        if (DataContext is CartViewModel vm && sender is TextBox { DataContext: CartItemViewModel row } &&
            vm.ApplyQuantityCommand.CanExecute(row)) vm.ApplyQuantityCommand.Execute(row);
    }
}
