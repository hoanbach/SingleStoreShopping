using System.Collections.ObjectModel;
using System.Data.Common;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.Images;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class ShoppingViewModel : ObservableObject, IDisposable
{
    private static readonly Category AllCategories = new() { CategoryId = 0, Name = "Tất cả" };
    private readonly CustomerCatalogService _catalog;
    private readonly CartService _cart;
    private readonly IProductDetailDialogService _details;
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _load;
    private CancellationTokenSource? _pageData;
    private Task? _pageDataTask;
    private CancellationTokenSource? _searchDelay;
    private CancellationTokenSource? _operation;
    private readonly ShoppingImageCache _imageCache = new();
    private int _version;
    private bool _disposed;
    private bool _isBusy;
    private bool _isAdding;
    private bool _syncingCategories;
    private string _searchText = string.Empty;
    private string? _errorMessage;
    private string? _notice;
    private Category? _selectedCategory = AllCategories;
    private ObservableCollection<ShoppingProduct> _products = new();
    private ObservableCollection<CartLine> _cartPreviewLines = new();
    private long _cartItemCount;
    private decimal _cartTotal;
    private IReadOnlyDictionary<int, BitmapSource?> _productImages = new Dictionary<int, BitmapSource?>();
    private IReadOnlyDictionary<int, BitmapSource?> _cartImages = new Dictionary<int, BitmapSource?>();

    public ObservableCollection<ShoppingProduct> Products { get => _products; private set { if (SetProperty(ref _products, value)) OnPropertyChanged(nameof(IsEmpty)); } }
    public ObservableCollection<CartLine> CartPreviewLines
    {
        get => _cartPreviewLines;
        private set { if (SetProperty(ref _cartPreviewLines, value)) OnPropertyChanged(nameof(IsCartEmpty)); }
    }
    public string FullName => _owner.FullName;
    public ObservableCollection<Category> Categories { get; } = new([AllCategories]);
    public Category? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            // Selector có thể gửi null khi cập nhật Items; chỉ thao tác chọn ID mới mới phát sinh lọc.
            if (_syncingCategories || value is null || value.CategoryId == _selectedCategory?.CategoryId) return;
            if (SetProperty(ref _selectedCategory, value)) _ = LoadCatalogAsync(refreshPage: false);
        }
    }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value ?? string.Empty)) ScheduleSearch(); } }
    public string? ErrorMessage { get => _errorMessage; private set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(IsEmpty)); } }
    public string? Notice { get => _notice; private set => SetProperty(ref _notice, value); }
    public bool IsBusy { get => _isBusy; private set { if (SetProperty(ref _isBusy, value)) OnPropertyChanged(nameof(IsEmpty)); } }
    public bool IsEmpty => !IsBusy && Products.Count == 0 && ErrorMessage is null;
    public bool IsCartEmpty => CartPreviewLines.Count == 0;
    public long CartItemCount { get => _cartItemCount; private set => SetProperty(ref _cartItemCount, value); }
    public decimal CartTotal { get => _cartTotal; private set => SetProperty(ref _cartTotal, value); }
    public IReadOnlyDictionary<int, BitmapSource?> ProductImages { get => _productImages; private set => SetProperty(ref _productImages, value); }
    public IReadOnlyDictionary<int, BitmapSource?> CartImages { get => _cartImages; private set => SetProperty(ref _cartImages, value); }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand<ShoppingProduct> AddCommand { get; }
    public IAsyncRelayCommand<ShoppingProduct> DetailCommand { get; }
    public IRelayCommand ViewCartCommand { get; }

    public ShoppingViewModel(CustomerCatalogService catalog, CartService cart, IProductDetailDialogService details,
        INavigationService navigation, IUserSession session)
    {
        _catalog = catalog;
        _cart = cart;
        _details = details;
        _navigation = navigation;
        _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần đăng nhập để mua sắm.");
        RefreshCommand = new AsyncRelayCommand(LoadAsync);
        AddCommand = new AsyncRelayCommand<ShoppingProduct>(AddAsync, p => CanAdd(p));
        DetailCommand = new AsyncRelayCommand<ShoppingProduct>(ShowDetailAsync, p => IsCurrent() && !_isAdding && p is not null);
        ViewCartCommand = new RelayCommand(() => _navigation.NavigateTo(PageRoute.CustomerCart), IsCurrent);
    }

    public Task LoadAsync() => LoadCatalogAsync(refreshPage: true);

    private async Task LoadCatalogAsync(bool refreshPage)
    {
        if (!IsCurrent()) return;
        CancelPendingSearch();
        _load?.Cancel();
        _load?.Dispose();
        _load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _load.Token;
        var version = ++_version;
        IsBusy = true;
        ErrorMessage = null;
        var search = SearchText;
        try
        {
            if (search.Length > 150)
            {
                if (version == _version)
                {
                    Products = new ObservableCollection<ShoppingProduct>();
                    ErrorMessage = "Từ khóa tìm kiếm tối đa 150 ký tự.";
                }
                return;
            }
            if (refreshPage)
            {
                _pageData?.Cancel();
                _pageData?.Dispose();
                _pageData = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _pageDataTask = LoadPageDataAsync(_pageData.Token);
            }
            // Đổi bộ lọc chỉ hủy lượt lọc cũ, không bỏ mất giỏ đang tải khi vừa vào/làm mới trang.
            if (_pageDataTask is not null) await _pageDataTask.WaitAsync(token);
            if (!CanApply(version, token)) return;
            int? categoryId = SelectedCategory?.CategoryId is > 0 ? SelectedCategory.CategoryId : null;
            var products = await _catalog.SearchAsync(search, categoryId, token);
            if (!CanApply(version, token)) return;
            var images = await _imageCache.PrepareAsync(products.Select(p => (p.ProductId, p.ImageData)), token);
            if (!CanApply(version, token)) return;
            ProductImages = images;
            Products = new ObservableCollection<ShoppingProduct>(products);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or ArgumentException)
        {
            if (version == _version && IsCurrent()) ErrorMessage = "Không tải được sản phẩm. Hãy kiểm tra kết nối và thử lại.";
        }
        finally { if (version == _version) IsBusy = false; }
    }

    private bool CanApply(int version, CancellationToken token) =>
        version == _version && !token.IsCancellationRequested && IsCurrent();

    private async Task LoadPageDataAsync(CancellationToken token)
    {
        var categories = await _catalog.GetCategoriesAsync(token);
        token.ThrowIfCancellationRequested();
        await RefreshCartSummaryAsync(token);
        if (!token.IsCancellationRequested && IsCurrent())
            SynchronizeCategories(categories, SelectedCategory?.CategoryId);
    }

    private void SynchronizeCategories(IReadOnlyList<Category> categories, int? selectedId)
    {
        _syncingCategories = true;
        try
        {
            Categories.Clear();
            Categories.Add(AllCategories);
            foreach (var category in categories) Categories.Add(category);
            _selectedCategory = categories.FirstOrDefault(c => c.CategoryId == selectedId) ?? AllCategories;
            OnPropertyChanged(nameof(SelectedCategory));
        }
        finally { _syncingCategories = false; }
    }

    private async Task AddAsync(ShoppingProduct? product)
    {
        if (!CanAdd(product)) return;
        _isAdding = true;
        UpdateCommands();
        _operation?.Dispose();
        _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _operation.Token;
        ErrorMessage = null;
        Notice = null;
        try
        {
            await _cart.AddAsync(product!.ProductId, 1, token);
            if (IsCurrent() && !token.IsCancellationRequested)
            { Notice = $"Đã thêm {product.Name} vào giỏ hàng."; await RefreshCartSummaryAsync(token); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            if (IsCurrent()) ErrorMessage = error is DbException
                ? "Không cập nhật được giỏ hàng. Hãy thử lại."
                : error.Message;
        }
        finally { _isAdding = false; UpdateCommands(); }
    }

    private async Task ShowDetailAsync(ShoppingProduct? product)
    {
        if (!IsCurrent() || _isAdding || product is null) return;
        _isAdding = true;
        UpdateCommands();
        _operation?.Dispose();
        _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _operation.Token;
        ErrorMessage = null;
        try
        {
            var fresh = await _catalog.GetDetailAsync(product.ProductId, token);
            if (!IsCurrent() || token.IsCancellationRequested) return;
            if (fresh is null) { ErrorMessage = "Sản phẩm không còn kinh doanh."; await LoadAsync(); return; }
            var quantity = _details.Show(fresh);
            if (quantity is > 0 && IsCurrent() && !token.IsCancellationRequested)
            {
                await _cart.AddAsync(fresh.ProductId, quantity.Value, token);
                if (IsCurrent() && !token.IsCancellationRequested)
                { Notice = $"Đã thêm {fresh.Name} vào giỏ hàng."; await RefreshCartSummaryAsync(token); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            if (IsCurrent()) ErrorMessage = error is DbException ? "Không tải được chi tiết sản phẩm." : error.Message;
        }
        finally { _isAdding = false; UpdateCommands(); }
    }

    private bool CanAdd(ShoppingProduct? product) => IsCurrent() && !_isAdding && product?.CanAddToCart == true;
    private void UpdateCommands()
    {
        AddCommand.NotifyCanExecuteChanged();
        DetailCommand.NotifyCanExecuteChanged();
    }
    private async Task RefreshCartSummaryAsync(CancellationToken token)
    {
        var lines = await _cart.GetLinesAsync(token);
        var images = await _imageCache.PrepareAsync(lines.Select(p => (p.ProductId, p.ImageData)), token);
        if (!IsCurrent() || token.IsCancellationRequested) return;
        CartImages = images;
        CartPreviewLines = new ObservableCollection<CartLine>(lines);
        CartItemCount = lines.Sum(line => (long)line.Quantity);
        CartTotal = lines.Sum(line => line.LineTotal);
    }
    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.CustomerShell && _navigation.CurrentPage == PageRoute.CustomerShopping;

    public void CancelPendingLoad()
    {
        _load?.Cancel();
        _pageData?.Cancel();
        _searchDelay?.Cancel();
        _operation?.Cancel();
        _version++;
        IsBusy = false;
    }

    private void ScheduleSearch()
    {
        if (!IsCurrent()) return;
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        _searchDelay = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _searchDelay.Token;
        _load?.Cancel();
        _version++; // Không cho kết quả của lượt tìm cũ xuất hiện trong lúc chờ debounce.
        IsBusy = false;
        _ = SearchAfterDelayAsync(token);
    }

    private async Task SearchAfterDelayAsync(CancellationToken token)
    {
        try { await Task.Delay(300, token); if (!token.IsCancellationRequested) await LoadCatalogAsync(refreshPage: false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void CancelPendingSearch()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        _searchDelay = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        _load?.Cancel();
        _searchDelay?.Cancel();
        _operation?.Cancel();
        _pageData?.Cancel();
        _load?.Dispose();
        _pageData?.Dispose();
        _searchDelay?.Dispose();
        _operation?.Dispose();
        _lifetime.Dispose();
    }
}
