using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class CategoryManagementViewModelTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task SummaryIconsAndDeleteAvailabilityFollowLoadedData()
    {
        var categories = new Categories();
        categories.Rows.AddRange([
            new Category { CategoryId = 1, Name = "Rau củ" },
            new Category { CategoryId = 2, Name = "Trái cây" },
            new Category { CategoryId = 3, Name = "Danh mục mới" }
        ]);
        using var vm = CreateViewModel(categories, new Products());
        var changes = new List<string>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName ?? string.Empty);

        await vm.LoadAsync();

        Xunit.Assert.Equal("3 danh mục · 1 sản phẩm", vm.SummaryText);
        Xunit.Assert.False(vm.IsEmpty);
        Xunit.Assert.Contains(nameof(vm.SummaryText), changes);
        Xunit.Assert.Equal("Vegetable", vm.Items[0].IconKind);
        Xunit.Assert.Equal("Fruit", vm.Items[1].IconKind);
        Xunit.Assert.Equal("Other", vm.Items[2].IconKind);
        Xunit.Assert.False(vm.RequestDeleteCommand.CanExecute(vm.Items[0]));
        Xunit.Assert.True(vm.RequestDeleteCommand.CanExecute(vm.Items[2]));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task AddEditCancelAndDeleteKeepSummaryAndEditStateCurrent()
    {
        var categories = new Categories();
        using var vm = CreateViewModel(categories, new Products(withSample: false));
        await vm.LoadAsync();
        Xunit.Assert.True(vm.IsEmpty);
        Xunit.Assert.Equal("0 danh mục · 0 sản phẩm", vm.SummaryText);

        vm.NewName = "Sữa & trứng";
        await vm.AddCommand.ExecuteAsync(null);
        Xunit.Assert.Equal("1 danh mục · 0 sản phẩm", vm.SummaryText);
        Xunit.Assert.Equal(string.Empty, vm.NewName);
        Xunit.Assert.Equal("Dairy", vm.Items.Single().IconKind);

        vm.BeginEditCommand.Execute(vm.Items.Single());
        Xunit.Assert.True(vm.Items.Single().IsEditing);
        vm.EditName = "Đồ uống";
        vm.CancelEditCommand.Execute(null);
        Xunit.Assert.False(vm.Items.Single().IsEditing);
        Xunit.Assert.Null(vm.Editing);

        vm.BeginEditCommand.Execute(vm.Items.Single());
        vm.EditName = "Đồ uống";
        await vm.SaveEditCommand.ExecuteAsync(null);
        Xunit.Assert.Equal("Đồ uống", vm.Items.Single().Name);
        Xunit.Assert.Equal("Drink", vm.Items.Single().IconKind);
        Xunit.Assert.False(vm.Items.Single().IsEditing);

        vm.RequestDeleteCommand.Execute(vm.Items.Single());
        await vm.ConfirmDeleteCommand.ExecuteAsync(null);
        Xunit.Assert.True(vm.IsEmpty);
        Xunit.Assert.Equal("0 danh mục · 0 sản phẩm", vm.SummaryText);
    }

    [Xunit.Fact]
    public void DialogBindsSummaryPlaceholderIconsAndDisabledDelete()
    {
        WpfTestHost.Run(() =>
        {
            var categories = new Categories();
            categories.Rows.AddRange([
                new Category { CategoryId = 1, Name = "Rau củ" },
                new Category { CategoryId = 2, Name = "Danh mục mới" }
            ]);
            using var vm = CreateViewModel(categories, new Products());
            vm.LoadAsync().GetAwaiter().GetResult();
            var dialog = new CategoryManagementDialog(vm);
            dialog.Show();
            try
            {
                dialog.UpdateLayout();
                Xunit.Assert.Equal(WindowStyle.SingleBorderWindow, dialog.WindowStyle);
                Xunit.Assert.Contains(FindVisuals<TextBlock>(dialog),
                    item => item.Text == "2 danh mục · 1 sản phẩm");
                var nameInput = Xunit.Assert.IsType<TextBox>(dialog.FindName("NewCategoryNameInput"));
                Xunit.Assert.Equal(string.Empty, nameInput.Text);
                var placeholder = Xunit.Assert.Single(FindVisuals<TextBlock>(dialog),
                    item => item.Text == "Tên danh mục mới...");
                Xunit.Assert.Equal(Visibility.Visible, placeholder.Visibility);
                nameInput.Text = "Thử";
                dialog.UpdateLayout();
                Xunit.Assert.Equal("Thử", vm.NewName);
                Xunit.Assert.Equal(Visibility.Collapsed, placeholder.Visibility);
                var deleteButtons = FindVisuals<Button>(dialog)
                    .Where(item => AutomationProperties.GetName(item).StartsWith("Xóa danh mục ", StringComparison.Ordinal))
                    .ToArray();
                Xunit.Assert.Equal(2, deleteButtons.Length);
                Xunit.Assert.False(deleteButtons[0].IsEnabled);
                Xunit.Assert.True(deleteButtons[1].IsEnabled);
                Xunit.Assert.Equal(300, ToolTipService.GetInitialShowDelay(deleteButtons[1]));
                Xunit.Assert.True(ToolTipService.GetShowOnDisabled(deleteButtons[0]));
                Xunit.Assert.Contains(FindVisuals<System.Windows.Shapes.Path>(dialog),
                    path => ReferenceEquals(path.Data, dialog.FindResource("CategoryVegetableIcon")));

                vm.BeginEditCommand.Execute(vm.Items[1]);
                dialog.UpdateLayout();
                var editInput = Xunit.Assert.Single(FindVisuals<TextBox>(dialog),
                    item => item.IsVisible && AutomationProperties.GetName(item) == "Tên danh mục đang sửa");
                Xunit.Assert.True(editInput.IsVisible);
                Xunit.Assert.Equal("Danh mục mới", editInput.Text);
                Xunit.Assert.Contains(FindVisuals<Border>(dialog),
                    item => item.DataContext is CategoryDisplay { CategoryId: 2 } &&
                            ReferenceEquals(item.BorderBrush, dialog.FindResource("AccentBrush")));
                vm.CancelEditCommand.Execute(null);
                dialog.UpdateLayout();
                Xunit.Assert.DoesNotContain(FindVisuals<TextBox>(dialog),
                    item => item.IsVisible && AutomationProperties.GetName(item) == "Tên danh mục đang sửa");

                var longName = new string('D', 100);
                for (var id = 3; id <= 30; id++)
                    categories.Rows.Add(new Category { CategoryId = id, Name = id == 3 ? longName : $"Danh mục dài {id}" });
                vm.LoadAsync().GetAwaiter().GetResult();
                dialog.Height = 500;
                dialog.Width = 520;
                dialog.UpdateLayout();
                Xunit.Assert.Contains(FindVisuals<ScrollViewer>(dialog),
                    item => item.Content is ItemsControl && item.ScrollableHeight > 0);
                Xunit.Assert.Contains(FindVisuals<TextBlock>(dialog),
                    item => item.Text == longName && item.TextTrimming == TextTrimming.CharacterEllipsis &&
                            Equals(item.ToolTip, longName));
                Xunit.Assert.True(nameInput.IsVisible);
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    private static IEnumerable<T> FindVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in FindVisuals<T>(child)) yield return descendant;
        }
    }

    private static CategoryManagementViewModel CreateViewModel(Categories categories, Products products)
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        return new CategoryManagementViewModel(
            new CategoryService(categories, session), new ProductService(products, session));
    }

    private sealed class Categories : ICategoryRepository
    {
        public List<Category> Rows { get; } = [];
        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Category>>(Rows.ToArray());
        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default)
        {
            var id = Rows.Count == 0 ? 1 : Rows.Max(item => item.CategoryId) + 1;
            Rows.Add(new Category { CategoryId = id, Name = name });
            return Task.FromResult(id);
        }
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default)
        {
            var row = Rows.SingleOrDefault(item => item.CategoryId == categoryId);
            if (row is null) return Task.FromResult(false);
            row.Name = name;
            return Task.FromResult(true);
        }
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.RemoveAll(item => item.CategoryId == categoryId) == 1);
    }

    private sealed class Products(bool withSample = true) : IProductRepository
    {
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
            ProductStockFilter stockFilter, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProductListItem>>(withSample
                ? [new ProductListItem(1, 1, "Rau củ", "Cà rốt", 10000m, null, 3, true, false)]
                : []);
        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
