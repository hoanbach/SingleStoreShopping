using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.Models;
using Supermarket.WPF.Images;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed class ProductFormViewModel : ObservableObject
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private readonly Product? _original;
    private string _name;
    private Category? _selectedCategory;
    private string _costPriceText;
    private string _priceText;
    private string _stockText;
    private bool _isActive;
    private string? _errorMessage;
    private byte[]? _imageData;
    private ImageSource? _previewImage;

    public ObservableCollection<Category> Categories { get; }
    public bool IsEdit => _original is not null;
    public string Title => IsEdit ? "Sửa sản phẩm" : "Thêm sản phẩm";
    public string SubmitLabel => IsEdit ? "Lưu thay đổi" : "Thêm sản phẩm";
    public int ExpectedStockQuantity => _original?.StockQuantity ?? 0;
    public IRelayCommand IncreaseStockCommand { get; }
    public IRelayCommand DecreaseStockCommand { get; }

    public string Name { get => _name; set => SetProperty(ref _name, value ?? string.Empty); }
    public Category? SelectedCategory { get => _selectedCategory; set => SetProperty(ref _selectedCategory, value); }
    public string CostPriceText
    {
        get => _costPriceText;
        set { if (SetProperty(ref _costPriceText, value ?? string.Empty)) NotifyMargin(); }
    }
    public string PriceText
    {
        get => _priceText;
        set { if (SetProperty(ref _priceText, value ?? string.Empty)) NotifyMargin(); }
    }
    public string StockText
    {
        get => _stockText;
        set { if (SetProperty(ref _stockText, value ?? string.Empty)) DecreaseStockCommand.NotifyCanExecuteChanged(); }
    }
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public ImageSource? PreviewImage { get => _previewImage; private set => SetProperty(ref _previewImage, value); }
    public bool HasImage => PreviewImage is not null;
    public string? PriceWarning
    {
        get
        {
            if (TryPrice(CostPriceText, out var cost) && TryPrice(PriceText, out var sale) && sale < cost)
                return $"Giá bán thấp hơn giá nhập {cost - sale:N0}đ; sản phẩm sẽ bán lỗ. Bạn vẫn có thể lưu.";
            return null;
        }
    }
    public string? ProfitMessage
    {
        get
        {
            if (!TryPrice(CostPriceText, out var cost) || !TryPrice(PriceText, out var sale) || sale < cost)
                return null;
            var profit = sale - cost;
            var percent = sale == 0 ? 0 : decimal.Round(profit / sale * 100, 0);
            return $"Lãi dự kiến: {profit:N0}đ ({percent:N0}%)";
        }
    }

    public ProductFormViewModel(Product? original, IReadOnlyList<Category> categories)
    {
        _original = original;
        Categories = new ObservableCollection<Category>(categories);
        _name = original?.Name ?? string.Empty;
        _selectedCategory = categories.FirstOrDefault(c => c.CategoryId == original?.CategoryId);
        _costPriceText = original?.CostPrice?.ToString("0.##", Vietnamese) ?? string.Empty;
        _priceText = original?.Price.ToString("0.##", Vietnamese) ?? string.Empty;
        _stockText = original?.StockQuantity.ToString(Vietnamese) ?? "0";
        _isActive = original?.IsActive ?? true;
        _imageData = original?.ImageData;
        _previewImage = ProductImageProcessor.TryCreatePreview(_imageData);
        IncreaseStockCommand = new RelayCommand(() => ChangeStock(1));
        DecreaseStockCommand = new RelayCommand(() => ChangeStock(-1), () =>
            int.TryParse(StockText, NumberStyles.None, Vietnamese, out var stock) && stock > 0);
    }

    private void ChangeStock(int delta)
    {
        if (!int.TryParse(StockText, NumberStyles.None, Vietnamese, out var stock)) return;
        if ((delta > 0 && stock == int.MaxValue) || (delta < 0 && stock == 0)) return;
        StockText = (stock + delta).ToString(Vietnamese);
    }

    private void NotifyMargin()
    {
        OnPropertyChanged(nameof(PriceWarning));
        OnPropertyChanged(nameof(ProfitMessage));
    }

    public void SetImage(byte[] imageData)
    {
        ArgumentNullException.ThrowIfNull(imageData);
        var preview = ProductImageProcessor.TryCreatePreview(imageData)
            ?? throw new ArgumentException("Không thể đọc ảnh đã chọn.", nameof(imageData));
        _imageData = imageData;
        PreviewImage = preview;
        OnPropertyChanged(nameof(HasImage));
    }

    public bool TryBuildProduct(out Product? product)
    {
        product = null;
        ErrorMessage = null;
        var name = Name.Trim();
        if (name.Length is < 1 or > 150)
            return Reject("Tên sản phẩm phải có từ 1 đến 150 ký tự.");
        if (SelectedCategory is null)
            return Reject("Vui lòng chọn danh mục.");
        decimal? cost = null;
        if (!string.IsNullOrWhiteSpace(CostPriceText))
        {
            if (!TryPrice(CostPriceText, out var parsedCost))
                return Reject("Giá nhập phải là số không âm, tối đa hai chữ số thập phân.");
            cost = parsedCost;
        }
        if (!IsEdit && cost is null)
            return Reject("Vui lòng nhập giá nhập cho sản phẩm mới.");
        if (!TryPrice(PriceText, out var price))
            return Reject("Giá bán phải là số không âm, tối đa hai chữ số thập phân.");
        if (!int.TryParse(StockText, NumberStyles.None, Vietnamese, out var stock) || stock < 0)
            return Reject("Tồn kho phải là số nguyên không âm.");

        product = new Product
        {
            ProductId = _original?.ProductId ?? 0,
            CategoryId = SelectedCategory.CategoryId,
            Name = name,
            CostPrice = cost,
            Price = price,
            StockQuantity = stock,
            IsActive = IsActive,
            ImageData = _imageData
        };
        return true;
    }

    private bool Reject(string message)
    {
        ErrorMessage = message;
        return false;
    }

    private static bool TryPrice(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, Vietnamese, out value) &&
        value >= 0 && value <= 9999999999999999.99m && decimal.Round(value, 2) == value;
}
