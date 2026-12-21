using System.Collections.ObjectModel;
using System.Data.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.Services;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed record CategoryDisplay(int CategoryId, string Name, int ProductCount, bool IsEditing = false)
{
    // Icon chỉ là cách trình bày từ tên danh mục; không thay đổi schema hay dữ liệu SQL.
    public string IconKind
    {
        get
        {
            var name = Name.Trim().ToLowerInvariant();
            if (name.Contains("rau")) return "Vegetable";
            if (name.Contains("trái cây") || name.Contains("hoa quả")) return "Fruit";
            if (name.Contains("sữa") || name.Contains("trứng")) return "Dairy";
            if (name.Contains("đồ uống") || name.Contains("nước")) return "Drink";
            if (name.Contains("đồ khô") || name.Contains("gia vị") || name.Contains("bánh") || name.Contains("mì")) return "Pantry";
            return "Other";
        }
    }
}

public sealed class CategoryManagementViewModel : ObservableObject, IDisposable
{
    private readonly CategoryService _categories;
    private readonly ProductService _products;
    private readonly CancellationTokenSource _lifetime = new();
    private ObservableCollection<CategoryDisplay> _items = new();
    private CategoryDisplay? _editing;
    private CategoryDisplay? _pendingDelete;
    private string _newName = string.Empty;
    private string _editName = string.Empty;
    private string? _errorMessage;
    private bool _isBusy;

    public ObservableCollection<CategoryDisplay> Items
    {
        get => _items;
        private set
        {
            if (SetProperty(ref _items, value))
            {
                OnPropertyChanged(nameof(SummaryText));
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }
    public string SummaryText => $"{Items.Count} danh mục · {Items.Sum(item => item.ProductCount)} sản phẩm";
    public bool IsEmpty => Items.Count == 0;
    public CategoryDisplay? Editing { get => _editing; private set => SetProperty(ref _editing, value); }
    public CategoryDisplay? PendingDelete { get => _pendingDelete; private set => SetProperty(ref _pendingDelete, value); }
    public string NewName { get => _newName; set => SetProperty(ref _newName, value ?? string.Empty); }
    public string EditName { get => _editName; set => SetProperty(ref _editName, value ?? string.Empty); }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public bool IsBusy { get => _isBusy; private set { if (SetProperty(ref _isBusy, value)) UpdateCommands(); } }
    public IAsyncRelayCommand AddCommand { get; }
    public IAsyncRelayCommand SaveEditCommand { get; }
    public IAsyncRelayCommand ConfirmDeleteCommand { get; }
    public IRelayCommand<CategoryDisplay> BeginEditCommand { get; }
    public IRelayCommand CancelEditCommand { get; }
    public IRelayCommand<CategoryDisplay> RequestDeleteCommand { get; }
    public IRelayCommand CancelDeleteCommand { get; }

    public CategoryManagementViewModel(CategoryService categories, ProductService products)
    {
        _categories = categories;
        _products = products;
        AddCommand = new AsyncRelayCommand(AddAsync, () => !IsBusy);
        SaveEditCommand = new AsyncRelayCommand(SaveEditAsync, () => !IsBusy && Editing is not null);
        ConfirmDeleteCommand = new AsyncRelayCommand(DeleteAsync, () => !IsBusy && PendingDelete is not null);
        BeginEditCommand = new RelayCommand<CategoryDisplay>(item =>
        {
            if (item is null) return;
            MarkEditing(item.CategoryId);
            EditName = item.Name;
            PendingDelete = null;
            UpdateCommands();
        }, item => !IsBusy && item is not null);
        CancelEditCommand = new RelayCommand(() => { MarkEditing(null); UpdateCommands(); });
        RequestDeleteCommand = new RelayCommand<CategoryDisplay>(item =>
        {
            PendingDelete = item;
            MarkEditing(null);
            UpdateCommands();
        }, item => !IsBusy && item is { ProductCount: 0 });
        CancelDeleteCommand = new RelayCommand(() => { PendingDelete = null; UpdateCommands(); });
    }

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var categories = await _categories.GetAllAsync(_lifetime.Token);
            var products = await _products.GetAllAsync(cancellationToken: _lifetime.Token);
            Items = new ObservableCollection<CategoryDisplay>(categories.Select(category =>
                new CategoryDisplay(category.CategoryId, category.Name,
                    products.Count(product => product.CategoryId == category.CategoryId))));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) { }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
        { ErrorMessage = "Không thể tải danh mục từ cơ sở dữ liệu."; }
        finally { IsBusy = false; }
    }

    private async Task AddAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        ErrorMessage = null;
        try { await _categories.AddAsync(NewName, _lifetime.Token); NewName = string.Empty; await ReloadAfterWriteAsync(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) { }
        catch (Exception ex) when (ex is ArgumentException or DbException or InvalidOperationException)
        { ErrorMessage = ex is ArgumentException ? ex.Message : "Không thể thêm danh mục; tên có thể đã tồn tại."; }
        finally { IsBusy = false; }
    }

    private async Task SaveEditAsync()
    {
        if (IsBusy || Editing is null) return;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var changed = await _categories.RenameAsync(Editing.CategoryId, EditName, _lifetime.Token);
            if (!changed) ErrorMessage = "Danh mục không còn tồn tại.";
            else { Editing = null; await ReloadAfterWriteAsync(); }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) { }
        catch (Exception ex) when (ex is ArgumentException or DbException or InvalidOperationException)
        { ErrorMessage = ex is ArgumentException ? ex.Message : "Không thể đổi tên danh mục; tên có thể đã tồn tại."; }
        finally { IsBusy = false; }
    }

    private async Task DeleteAsync()
    {
        if (IsBusy || PendingDelete is null) return;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var deleted = await _categories.DeleteIfUnusedAsync(PendingDelete.CategoryId, _lifetime.Token);
            if (!deleted) ErrorMessage = "Danh mục đang có sản phẩm hoặc không còn tồn tại; không thể xóa.";
            else { PendingDelete = null; await ReloadAfterWriteAsync(); }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (UnauthorizedAccessException) { }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        { ErrorMessage = "Không thể xóa danh mục. Vui lòng thử lại."; }
        finally { IsBusy = false; }
    }

    private async Task ReloadAfterWriteAsync()
    {
        var categories = await _categories.GetAllAsync(_lifetime.Token);
        var products = await _products.GetAllAsync(cancellationToken: _lifetime.Token);
        Items = new ObservableCollection<CategoryDisplay>(categories.Select(category =>
            new CategoryDisplay(category.CategoryId, category.Name,
                products.Count(product => product.CategoryId == category.CategoryId))));
        UpdateCommands();
    }

    private void MarkEditing(int? categoryId)
    {
        Items = new ObservableCollection<CategoryDisplay>(Items.Select(item =>
            item with { IsEditing = item.CategoryId == categoryId }));
        Editing = categoryId is null ? null : Items.FirstOrDefault(item => item.CategoryId == categoryId);
    }

    private void UpdateCommands()
    {
        AddCommand.NotifyCanExecuteChanged();
        SaveEditCommand.NotifyCanExecuteChanged();
        ConfirmDeleteCommand.NotifyCanExecuteChanged();
        BeginEditCommand.NotifyCanExecuteChanged();
        RequestDeleteCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _lifetime.Cancel();
    }
}
