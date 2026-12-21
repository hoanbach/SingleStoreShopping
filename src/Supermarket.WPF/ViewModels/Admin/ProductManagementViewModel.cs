using System.Collections.ObjectModel;
using System.Data.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed class ProductManagementViewModel : ObservableObject, IDisposable
{
    private static readonly Category AllCategoriesOption = new() { CategoryId = 0, Name = "Tất cả danh mục" };
    private readonly ProductService _products;
    private readonly CategoryService _categories;
    private readonly IDialogService _dialogs;
    private readonly ICatalogDialogService _catalogDialogs;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _loadToken;
    private CancellationTokenSource? _searchDelayToken;
    private IReadOnlyList<ProductListItem> _scopedProducts = [];
    private ObservableCollection<ProductListItem> _items = new();
    private ObservableCollection<Category> _categoryItems = new([AllCategoriesOption]);
    private ProductListItem? _selectedProduct;
    private Category? _selectedCategory = AllCategoriesOption;
    private ProductStockFilter _stockFilter;
    private string _searchText = string.Empty;
    private string? _errorMessage;
    private bool _isBusy;
    private bool _isWriting;
    private bool _syncingCategories;
    private bool _disposed;
    private int _loadVersion;
    private int _allCount;
    private int _inStockCount;
    private int _lowStockCount;
    private int _outOfStockCount;

    public ObservableCollection<ProductListItem> Items
    {
        get => _items;
        private set
        {
            if (SetProperty(ref _items, value)) OnPropertyChanged(nameof(IsEmpty));
        }
    }
    public ObservableCollection<Category> CategoryItems { get => _categoryItems; private set => SetProperty(ref _categoryItems, value); }
    public ProductListItem? SelectedProduct { get => _selectedProduct; set { if (SetProperty(ref _selectedProduct, value)) UpdateCommands(); } }
    public Category? SelectedCategory
    {
        get => _selectedCategory;
        set { if (SetProperty(ref _selectedCategory, value) && !_syncingCategories) _ = LoadAsync(); }
    }
    public ProductStockFilter StockFilter
    {
        get => _stockFilter;
        private set { if (SetProperty(ref _stockFilter, value)) ApplyStockFilter(); }
    }
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value ?? string.Empty)) return;
            CancelPendingLoad();
            ScheduleSearch();
        }
    }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                UpdateCommands();
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }
    public bool IsEmpty => Items.Count == 0 && !IsBusy;
    public bool IsAllSelected => StockFilter == ProductStockFilter.All;
    public bool IsInStockSelected => StockFilter == ProductStockFilter.InStock;
    public bool IsLowStockSelected => StockFilter == ProductStockFilter.LowStock;
    public bool IsOutOfStockSelected => StockFilter == ProductStockFilter.OutOfStock;
    public int AllCount { get => _allCount; private set => SetProperty(ref _allCount, value); }
    public int InStockCount { get => _inStockCount; private set => SetProperty(ref _inStockCount, value); }
    public int LowStockCount { get => _lowStockCount; private set => SetProperty(ref _lowStockCount, value); }
    public int OutOfStockCount { get => _outOfStockCount; private set => SetProperty(ref _outOfStockCount, value); }

    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand SearchCommand { get; }
    public IAsyncRelayCommand AddCommand { get; }
    public IAsyncRelayCommand<ProductListItem> EditCommand { get; }
    public IAsyncRelayCommand CategoryCommand { get; }
    public IAsyncRelayCommand DiscontinueCommand { get; }
    public IAsyncRelayCommand IncreaseStockCommand { get; }
    public IAsyncRelayCommand DecreaseStockCommand { get; }
    public IRelayCommand AllFilterCommand { get; }
    public IRelayCommand InStockFilterCommand { get; }
    public IRelayCommand LowStockFilterCommand { get; }
    public IRelayCommand OutOfStockFilterCommand { get; }
    public IRelayCommand ClearCategoryCommand { get; }

    public ProductManagementViewModel(ProductService products, CategoryService categories,
        IDialogService dialogs, ICatalogDialogService catalogDialogs, IUserSession session)
    {
        _products = products;
        _categories = categories;
        _dialogs = dialogs;
        _catalogDialogs = catalogDialogs;
        _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần đăng nhập để quản lý sản phẩm.");
        RefreshCommand = new AsyncRelayCommand(() => LoadAsync());
        SearchCommand = new AsyncRelayCommand(() => LoadAsync());
        AddCommand = new AsyncRelayCommand(AddAsync, CanWrite);
        EditCommand = new AsyncRelayCommand<ProductListItem>(EditAsync,
            item => CanWrite() && (item ?? SelectedProduct) is not null);
        CategoryCommand = new AsyncRelayCommand(ManageCategoriesAsync, CanWrite);
        DiscontinueCommand = new AsyncRelayCommand(DiscontinueAsync, () => CanWrite() && SelectedProduct?.IsActive == true);
        IncreaseStockCommand = new AsyncRelayCommand(() => AdjustStockAsync(1), () => CanWrite() && SelectedProduct is not null);
        DecreaseStockCommand = new AsyncRelayCommand(() => AdjustStockAsync(-1), () => CanWrite() && SelectedProduct?.StockQuantity > 0);
        AllFilterCommand = new RelayCommand(() => SetFilter(ProductStockFilter.All));
        InStockFilterCommand = new RelayCommand(() => SetFilter(ProductStockFilter.InStock));
        LowStockFilterCommand = new RelayCommand(() => SetFilter(ProductStockFilter.LowStock));
        OutOfStockFilterCommand = new RelayCommand(() => SetFilter(ProductStockFilter.OutOfStock));
        ClearCategoryCommand = new RelayCommand(() => SelectedCategory = AllCategoriesOption);
    }

    public async Task LoadAsync()
    {
        if (!IsCurrentSession()) return;
        CancelPendingSearch();
        _loadToken?.Cancel();
        _loadToken?.Dispose();
        _loadToken = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _loadToken.Token;
        var version = ++_loadVersion;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var categories = await _categories.GetAllAsync(token);
            int? selectedId = SelectedCategory?.CategoryId is > 0 ? SelectedCategory.CategoryId : null;
            // Lấy tập theo tên/danh mục trước để số trên bốn pill không phụ thuộc pill đang chọn.
            var products = await _products.GetAllAsync(SearchText, selectedId, ProductStockFilter.All, token);
            if (version != _loadVersion || !IsCurrentSession()) return;
            _syncingCategories = true;
            try
            {
                CategoryItems = new ObservableCollection<Category>([AllCategoriesOption, .. categories]);
                _selectedCategory = categories.FirstOrDefault(c => c.CategoryId == selectedId) ?? AllCategoriesOption;
                OnPropertyChanged(nameof(SelectedCategory));
            }
            finally { _syncingCategories = false; }
            _scopedProducts = products;
            AllCount = products.Count;
            InStockCount = products.Count(item => item.StockQuantity >= 5);
            LowStockCount = products.Count(item => item.StockQuantity is >= 1 and <= 4);
            OutOfStockCount = products.Count(item => item.StockQuantity == 0);
            ApplyStockFilter();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) when (!IsCurrentSession()) { }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
        {
            if (version == _loadVersion && IsCurrentSession())
                ErrorMessage = "Không thể tải sản phẩm. Vui lòng kiểm tra kết nối hoặc bộ lọc.";
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsBusy = false;
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    private void SetFilter(ProductStockFilter filter)
    {
        if (StockFilter == filter) return;
        StockFilter = filter;
        OnPropertyChanged(nameof(IsAllSelected));
        OnPropertyChanged(nameof(IsInStockSelected));
        OnPropertyChanged(nameof(IsLowStockSelected));
        OnPropertyChanged(nameof(IsOutOfStockSelected));
    }

    private void ApplyStockFilter()
    {
        Items = new ObservableCollection<ProductListItem>(_scopedProducts.Where(item => StockFilter switch
        {
            ProductStockFilter.InStock => item.StockQuantity >= 5,
            ProductStockFilter.LowStock => item.StockQuantity is >= 1 and <= 4,
            ProductStockFilter.OutOfStock => item.StockQuantity == 0,
            _ => true
        }));
        SelectedProduct = null;
    }

    private void ScheduleSearch()
    {
        CancelPendingSearch();
        if (!IsCurrentSession()) return;
        var source = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _searchDelayToken = source;
        _ = SearchAfterDelayAsync(source.Token);
    }

    private async Task SearchAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(300, token);
            if (!token.IsCancellationRequested && IsCurrentSession()) await LoadAsync();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void CancelPendingSearch()
    {
        var source = _searchDelayToken;
        _searchDelayToken = null;
        source?.Cancel();
        source?.Dispose();
    }

    private bool CanWrite() => !IsBusy && IsCurrentSession();
    private bool IsCurrentSession() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser);

    private async Task AddAsync()
    {
        if (!CanWrite()) return;
        var editor = new ProductFormViewModel(null, CategoryItems.Where(item => item.CategoryId > 0).ToArray());
        var product = _catalogDialogs.ShowProductForm(editor);
        if (product is null || !IsCurrentSession()) return;
        await WriteAsync(async token => { await _products.AddAsync(product, token); return true; },
            "Không thể thêm sản phẩm; kiểm tra danh mục hoặc dữ liệu nhập.");
    }

    private async Task EditAsync(ProductListItem? chosen)
    {
        if (!CanWrite() || (chosen ?? SelectedProduct) is not { } original) return;
        try
        {
            var product = await _products.GetByIdAsync(original.ProductId, _lifetime.Token);
            if (product is null) { ErrorMessage = "Sản phẩm không còn tồn tại."; return; }
            if (!IsCurrentSession()) return;
            var editor = new ProductFormViewModel(product, CategoryItems.Where(item => item.CategoryId > 0).ToArray());
            var changed = _catalogDialogs.ShowProductForm(editor);
            if (changed is null || !IsCurrentSession()) return;
            await WriteAsync(token => _products.UpdateAsync(changed, editor.ExpectedStockQuantity, token),
                "Sản phẩm hoặc tồn kho đã thay đổi. Vui lòng tải lại trước khi lưu.");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) when (!IsCurrentSession()) { }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
        { ErrorMessage = "Không thể mở sản phẩm để sửa."; }
    }

    private async Task ManageCategoriesAsync()
    {
        if (!CanWrite()) return;
        using var vm = new CategoryManagementViewModel(_categories, _products);
        await vm.LoadAsync();
        if (!IsCurrentSession()) return;
        _catalogDialogs.ShowCategoryManager(vm);
        if (IsCurrentSession()) await LoadAsync();
    }

    private async Task DiscontinueAsync()
    {
        if (!CanWrite() || SelectedProduct is null) return;
        var item = SelectedProduct;
        if (!_dialogs.Confirm("Ngừng kinh doanh", $"Ngừng kinh doanh sản phẩm {item.Name}? Sản phẩm sẽ được giữ trong cơ sở dữ liệu.")) return;
        if (!IsCurrentSession()) return;
        await WriteAsync(token => _products.DiscontinueAsync(item.ProductId, token),
            "Không thể ngừng kinh doanh sản phẩm này.");
    }

    private Task AdjustStockAsync(int delta)
    {
        if (!CanWrite() || SelectedProduct is null) return Task.CompletedTask;
        var item = SelectedProduct;
        return WriteAsync(token => _products.AdjustStockAsync(item.ProductId, delta, token),
            "Không thể điều chỉnh tồn kho; sản phẩm có thể đã thay đổi.");
    }

    private async Task WriteAsync(Func<CancellationToken, Task<bool>> operation, string failure)
    {
        _isWriting = true;
        IsBusy = true;
        ErrorMessage = null;
        var succeeded = false;
        try
        {
            succeeded = await operation(_lifetime.Token);
            if (!succeeded && IsCurrentSession()) ErrorMessage = failure;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) when (!IsCurrentSession()) { }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
        { if (IsCurrentSession()) ErrorMessage = failure; }
        finally { _isWriting = false; IsBusy = false; }
        if (succeeded && IsCurrentSession()) await LoadAsync();
    }

    private void UpdateCommands()
    {
        AddCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        CategoryCommand.NotifyCanExecuteChanged();
        DiscontinueCommand.NotifyCanExecuteChanged();
        IncreaseStockCommand.NotifyCanExecuteChanged();
        DecreaseStockCommand.NotifyCanExecuteChanged();
    }

    public void CancelPendingLoad()
    {
        _loadVersion++;
        _loadToken?.Cancel();
        if (!_isWriting) IsBusy = false;
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingSearch();
        _loadToken?.Cancel();
        _lifetime.Cancel();
    }
}
