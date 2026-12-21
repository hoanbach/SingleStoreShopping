using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class ProductDetailViewModel : ObservableObject
{
    private int _quantity = 1;
    public ShoppingProduct Product { get; }
    public int Quantity
    {
        get => _quantity;
        set
        {
            if (SetProperty(ref _quantity, value))
            {
                IncreaseCommand.NotifyCanExecuteChanged();
                DecreaseCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(Total));
            }
        }
    }
    public decimal Total => Product.Price * Quantity;
    public IRelayCommand IncreaseCommand { get; }
    public IRelayCommand DecreaseCommand { get; }

    public ProductDetailViewModel(ShoppingProduct product)
    {
        Product = product ?? throw new ArgumentNullException(nameof(product));
        IncreaseCommand = new RelayCommand(() => Quantity++, () => Quantity < Product.StockQuantity);
        DecreaseCommand = new RelayCommand(() => Quantity--, () => Quantity > 1);
    }
}
