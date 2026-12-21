using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.Views.Admin;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ProductManagementViewModelTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task StockPillsCountWithinSearchAndCategoryAndKeepStoppedProductsVisible()
    {
        var products = new Products();
        using var vm = CreateViewModel(products, out var catalog);
        await vm.LoadAsync();
        Xunit.Assert.Equal("Tất cả danh mục", vm.SelectedCategory?.Name);
        Xunit.Assert.Equal((4, 2, 1, 1),
            (vm.AllCount, vm.InStockCount, vm.LowStockCount, vm.OutOfStockCount));
        Xunit.Assert.Contains(vm.Items, item => item.StockStatus == "Ngừng bán");

        vm.InStockFilterCommand.Execute(null);
        Xunit.Assert.Equal(2, vm.Items.Count);
        Xunit.Assert.Equal(4, vm.AllCount);
        Xunit.Assert.Equal(ProductStockFilter.All, products.LastStockFilter);
        vm.LowStockFilterCommand.Execute(null);
        Xunit.Assert.Single(vm.Items);
        Xunit.Assert.Equal("Sắp hết", vm.Items.Single().StockStatus);
        vm.OutOfStockFilterCommand.Execute(null);
        Xunit.Assert.Single(vm.Items);
        Xunit.Assert.Equal("Hết hàng", vm.Items.Single().StockStatus);

        vm.SelectedCategory = vm.CategoryItems.Single(item => item.Name == "Rau củ");
        await vm.LoadAsync();
        Xunit.Assert.Equal((2, 1, 1, 0),
            (vm.AllCount, vm.InStockCount, vm.LowStockCount, vm.OutOfStockCount));
        vm.AllFilterCommand.Execute(null);
        Xunit.Assert.Equal(2, vm.Items.Count);
        vm.SearchText = "Cà";
        await vm.SearchCommand.ExecuteAsync(null); // Enter tải ngay, hủy lần debounce đang đợi.
        Xunit.Assert.Equal((1, 1, 0, 0),
            (vm.AllCount, vm.InStockCount, vm.LowStockCount, vm.OutOfStockCount));
        Xunit.Assert.Equal("Cà rốt", vm.Items.Single().Name);

        vm.SelectedCategory = vm.CategoryItems[0];
        await vm.LoadAsync();
        Xunit.Assert.Equal("Tất cả danh mục", vm.SelectedCategory?.Name);
        Xunit.Assert.Equal(1, vm.AllCount);
        vm.SearchText = string.Empty;
        await vm.LoadAsync();
        await vm.AddCommand.ExecuteAsync(null);
        Xunit.Assert.True(catalog.ProductFormOpened);
        Xunit.Assert.DoesNotContain(catalog.LastProductForm!.Categories, item => item.CategoryId == 0);
        await vm.EditCommand.ExecuteAsync(vm.Items.Single(item => !item.IsActive));
        Xunit.Assert.Equal(2, catalog.ProductFormOpenCount);
        Xunit.Assert.DoesNotContain(catalog.LastProductForm!.Categories, item => item.CategoryId == 0);
        Xunit.Assert.False(catalog.LastProductForm.IsActive);
        products.AddSample(new ProductListItem(5, 1, "Rau củ", "Rau mới", 9000m, 5000m, 2, true, false));
        await vm.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Equal((5, 2, 2, 1),
            (vm.AllCount, vm.InStockCount, vm.LowStockCount, vm.OutOfStockCount));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task LaterSearchWinsWhenOldQueryFinishesLast()
    {
        var products = new Products { HoldFirstSearch = true };
        using var vm = CreateViewModel(products, out _);
        vm.SearchText = "Cà";
        var oldLoad = vm.LoadAsync();
        await products.FirstSearchStarted.Task.WaitAsync(TimeSpan.FromSeconds(3), Xunit.TestContext.Current.CancellationToken);
        vm.SearchText = "Cam";
        await vm.LoadAsync();
        products.ReleaseFirstSearch();
        await oldLoad;
        Xunit.Assert.Equal("Cam sành", vm.Items.Single().Name);
        Xunit.Assert.False(vm.IsBusy);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task TypingDebouncesButExplicitSearchRunsImmediately()
    {
        var products = new Products();
        using var vm = CreateViewModel(products, out _);
        vm.SearchText = "C";
        vm.SearchText = "Cà";
        await products.FirstSearchStarted.Task.WaitAsync(TimeSpan.FromSeconds(3), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(1, products.QueryCount);
        Xunit.Assert.Equal("Cà", products.LastSearch);
        vm.SearchText = "Cam";
        await vm.SearchCommand.ExecuteAsync(null);
        Xunit.Assert.Equal("Cam", products.LastSearch);
        Xunit.Assert.Equal(2, products.QueryCount);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task LeavingAdminSessionCancelsPendingDebounce()
    {
        var products = new Products();
        var vm = CreateViewModel(products, out _);
        vm.SearchText = "Cà";
        vm.Dispose();
        await Task.Delay(350, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(0, products.QueryCount);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void PriceConverterUsesVietnameseSeparatorsAndDoesNotInventMissingCost()
    {
        var converter = new ProductPriceConverter();
        Xunit.Assert.Equal("40.000đ", converter.Convert(40000m, typeof(string), null!, CultureInfo.InvariantCulture));
        Xunit.Assert.Equal("—", converter.Convert(null, typeof(string), null!, CultureInfo.InvariantCulture));
        Xunit.Assert.Equal("0đ", converter.Convert(0m, typeof(string), null!, CultureInfo.InvariantCulture));
    }

    [Xunit.Fact]
    public void ProductViewLoadsCustomControlsSevenColumnsAndNullPrice()
    {
        WpfTestHost.Run(() =>
        {
            var products = new Products();
            using var vm = CreateViewModel(products, out _);
            vm.LoadAsync().GetAwaiter().GetResult();
            var view = new ProductManagementView { DataContext = vm };
            var window = new Window { Content = view, Width = 1280, Height = 720 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var grid = Xunit.Assert.IsType<DataGrid>(view.FindName("ProductsGrid"));
                Xunit.Assert.Equal(7, grid.Columns.Count);
                Xunit.Assert.Same(vm.Items, grid.ItemsSource);
                var allPill = Xunit.Assert.Single(Visuals<Button>(window),
                    item => ReferenceEquals(item.Command, vm.AllFilterCommand));
                Xunit.Assert.Contains(Visuals<TextBlock>(allPill), item => item.Text == "Tất cả");
                Xunit.Assert.Contains(Visuals<TextBlock>(allPill), item => item.Text == "4");
                Xunit.Assert.Equal(true, allPill.Tag);
                Xunit.Assert.Equal(Color.FromRgb(0x16, 0x2A, 0x19), ((SolidColorBrush)allPill.Background).Color);
                Xunit.Assert.Equal(Color.FromRgb(0xFD, 0xF1, 0xD3),
                    ((SolidColorBrush)Visuals<TextBlock>(allPill).First().Foreground).Color);
                var search = Xunit.Assert.IsType<TextBox>(view.FindName("SearchBox"));
                Xunit.Assert.False(BindingOperations.GetBindingExpression(search, TextBox.TextProperty)!.HasError);
                Xunit.Assert.Contains(Visuals<TextBlock>(window), item => item.Text == "Tìm theo tên sản phẩm...");
                var combo = Xunit.Assert.IsType<ComboBox>(view.FindName("CategoryFilter"));
                Xunit.Assert.Equal("Tất cả danh mục", ((Category)combo.SelectedItem).Name);
                Xunit.Assert.False(BindingOperations.GetBindingExpression(combo, ComboBox.SelectedItemProperty)!.HasError);
                combo.IsDropDownOpen = true;
                window.UpdateLayout();
                Xunit.Assert.True(combo.IsDropDownOpen);
                combo.IsDropDownOpen = false;
                combo.SelectedItem = combo.Items[1];
                window.UpdateLayout();
                Xunit.Assert.Equal("Rau củ", vm.SelectedCategory?.Name);
                Xunit.Assert.Contains(Visuals<TextBlock>(grid), item => item.Text == "40.000đ");
                Xunit.Assert.Contains(Visuals<TextBlock>(grid), item => item.Text == "—");
                vm.SelectedCategory = vm.CategoryItems[0];
                window.UpdateLayout();
                Xunit.Assert.Contains(Visuals<TextBlock>(grid), item => item.Text == "Ngừng bán");
                Xunit.Assert.Contains(Visuals<Border>(grid),
                    item => item.DataContext is ProductListItem { IsActive: false } &&
                            item.Background is SolidColorBrush brush && brush.Color == Color.FromRgb(0xE2, 0xE2, 0xE2));
                var refresh = Xunit.Assert.IsType<Button>(view.FindName("RefreshButton"));
                Xunit.Assert.Equal("Làm mới danh sách", AutomationProperties.GetName(refresh));
                window.Width = 900;
                window.Height = 600;
                for (var id = 5; id <= 55; id++)
                    products.AddSample(new ProductListItem(id, 1, "Rau củ",
                        id == 5 ? new string('S', 150) : $"Sản phẩm {id}",
                        10000m, null, 5, true, false));
                vm.LoadAsync().GetAwaiter().GetResult();
                window.UpdateLayout();
                Xunit.Assert.True(grid.ActualHeight > 0);
                Xunit.Assert.Contains(Visuals<ScrollViewer>(grid), item => item.ScrollableHeight > 0);
                Xunit.Assert.Equal(55, vm.Items.Count);
            }
            finally { window.Close(); }
        });
    }

    private static ProductManagementViewModel CreateViewModel(Products products, out CatalogDialogs catalog)
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        catalog = new CatalogDialogs();
        return new ProductManagementViewModel(
            new ProductService(products, session), new CategoryService(new Categories(), session),
            new Dialogs(), catalog, session);
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Visuals<T>(child)) yield return nested;
        }
    }

    private sealed class Categories : ICategoryRepository
    {
        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Category>>([
                new Category { CategoryId = 1, Name = "Rau củ" },
                new Category { CategoryId = 2, Name = "Trái cây" }
            ]);
        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Products : IProductRepository
    {
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        private readonly TaskCompletionSource<IReadOnlyList<ProductListItem>> _held =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FirstSearchStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HoldFirstSearch { get; set; }
        public int QueryCount { get; private set; }
        public string? LastSearch { get; private set; }
        public ProductStockFilter LastStockFilter { get; private set; }
        private readonly List<ProductListItem> _rows =
        [
            new(1, 1, "Rau củ", "Cà rốt", 40000m, null, 7, true, false),
            new(2, 1, "Rau củ", "Xà lách", 15000m, 8000m, 3, true, false),
            new(3, 2, "Trái cây", "Bơ sáp", 60000m, 40000m, 0, true, false),
            new(4, 2, "Trái cây", "Cam sành", 35000m, 22000m, 8, false, false)
        ];
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
            ProductStockFilter stockFilter, CancellationToken cancellationToken = default)
        {
            QueryCount++;
            LastSearch = search;
            LastStockFilter = stockFilter;
            if (!string.IsNullOrWhiteSpace(search)) FirstSearchStarted.TrySetResult();
            if (HoldFirstSearch && search == "Cà") return _held.Task;
            return Task.FromResult<IReadOnlyList<ProductListItem>>(_rows
                .Where(item => (categoryId is null || item.CategoryId == categoryId) &&
                               (string.IsNullOrWhiteSpace(search) ||
                                item.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToArray());
        }
        public void AddSample(ProductListItem item) => _rows.Add(item);
        public void ReleaseFirstSearch() => _held.TrySetResult(_rows.Where(item => item.Name == "Cà rốt").ToArray());
        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default)
        {
            var row = _rows.SingleOrDefault(item => item.ProductId == productId);
            return Task.FromResult(row is null ? null : new Product
            {
                ProductId = row.ProductId, CategoryId = row.CategoryId, Name = row.Name,
                Price = row.Price, CostPrice = row.CostPrice, StockQuantity = row.StockQuantity,
                IsActive = row.IsActive
            });
        }
        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Dialogs : IDialogService
    {
        public bool Confirm(string title, string message) => false;
        public void ShowError(string title, string message) { }
        public void CloseOpenDialogs() { }
    }

    private sealed class CatalogDialogs : ICatalogDialogService
    {
        public bool ProductFormOpened { get; private set; }
        public int ProductFormOpenCount { get; private set; }
        public ProductFormViewModel? LastProductForm { get; private set; }
        public Product? ShowProductForm(ProductFormViewModel viewModel)
        {
            ProductFormOpened = true;
            ProductFormOpenCount++;
            LastProductForm = viewModel;
            return null;
        }
        public void ShowCategoryManager(CategoryManagementViewModel viewModel) { }
    }
}
