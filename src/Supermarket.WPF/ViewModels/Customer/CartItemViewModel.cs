using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Supermarket.Core.DTOs;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class CartItemViewModel : ObservableObject
{
    private CartLine _line;
    private string _quantityText;
    public CartLine Line => _line;
    public int CartItemId => _line.CartItemId;
    public int ProductId => _line.ProductId;
    public string ProductName => _line.ProductName;
    public decimal UnitPrice => _line.UnitPrice;
    public decimal LineTotal => _line.LineTotal;
    public int Quantity => _line.Quantity;
    public bool IsAvailable => _line.IsAvailable;
    public bool CanEditQuantity => _line.IsActive && _line.StockQuantity > 0;
    public string StockMessage => !_line.IsActive ? "Ngừng kinh doanh — hãy xóa khỏi giỏ." : _line.StockQuantity == 0
        ? "Hết hàng — hãy xóa khỏi giỏ." : !_line.IsAvailable
        ? $"Chỉ còn {_line.StockQuantity} sản phẩm. Nhập số lượng phù hợp hoặc xóa."
        : $"Còn {_line.StockQuantity} sản phẩm";
    public string QuantityText
    {
        get => _quantityText;
        set
        {
            if (SetProperty(ref _quantityText, value ?? string.Empty))
                OnPropertyChanged(nameof(ValidationMessage));
        }
    }
    public string? ValidationMessage => TryGetQuantity(out _) ? null :
        CanEditQuantity ? $"Nhập số nguyên từ 1 đến {_line.StockQuantity}." : "Sản phẩm hiện không thể mua.";

    public CartItemViewModel(CartLine line)
    {
        _line = line;
        _quantityText = line.Quantity.ToString(CultureInfo.InvariantCulture);
    }

    public bool TryGetQuantity(out int quantity) =>
        int.TryParse(QuantityText, NumberStyles.None, CultureInfo.InvariantCulture, out quantity) &&
        CanEditQuantity && quantity > 0 && quantity <= _line.StockQuantity;

    public void ResetQuantity() => QuantityText = Quantity.ToString(CultureInfo.InvariantCulture);

    internal void Update(CartLine line)
    {
        _line = line;
        ResetQuantity();
        OnPropertyChanged(string.Empty);
    }
}
