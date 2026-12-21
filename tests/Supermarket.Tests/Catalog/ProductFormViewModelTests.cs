using Supermarket.Core.DTOs;
using Supermarket.Core.Models;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.Tests.Catalog;

public sealed class ProductFormViewModelTests
{
    private static readonly Category Category = new() { CategoryId = 1, Name = "Rau củ" };

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void NewProductNeedsCostAndValidIntegerStockButAllowsSaleBelowCost()
    {
        var form = new ProductFormViewModel(null, [Category])
        {
            Name = "Xà lách xoăn",
            SelectedCategory = Category,
            PriceText = "15.000",
            StockText = "-1"
        };
        Xunit.Assert.False(form.TryBuildProduct(out _));
        form.StockText = "20";
        Xunit.Assert.False(form.TryBuildProduct(out _));
        form.CostPriceText = "20.000";
        Xunit.Assert.NotNull(form.PriceWarning);
        form.IncreaseStockCommand.Execute(null);
        Xunit.Assert.Equal("21", form.StockText);
        form.DecreaseStockCommand.Execute(null);
        Xunit.Assert.Equal("20", form.StockText);
        Xunit.Assert.True(form.TryBuildProduct(out var product));
        Xunit.Assert.NotNull(product);
        Xunit.Assert.Equal(20000m, product.CostPrice);
        Xunit.Assert.Equal(15000m, product.Price);
        Xunit.Assert.Equal(20, product.StockQuantity);
        Xunit.Assert.True(product.IsActive);
        Xunit.Assert.Null(product.ImageData);
        Xunit.Assert.False(form.HasImage);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void EditingLegacyProductPreservesUnknownCostAndCanReactivate()
    {
        var original = new Product
        {
            ProductId = 7, CategoryId = 1, Name = "Sản phẩm cũ", Price = 10,
            CostPrice = null, StockQuantity = 4, IsActive = false
        };
        var form = new ProductFormViewModel(original, [Category]) { IsActive = true, StockText = "6" };
        Xunit.Assert.True(form.TryBuildProduct(out var changed));
        Xunit.Assert.NotNull(changed);
        Xunit.Assert.Equal(7, changed.ProductId);
        Xunit.Assert.Equal(4, form.ExpectedStockQuantity);
        Xunit.Assert.Equal(6, changed.StockQuantity);
        Xunit.Assert.Null(changed.CostPrice);
        Xunit.Assert.True(changed.IsActive);
        Xunit.Assert.Null(form.PriceWarning);
        form.CostPriceText = "5";
        Xunit.Assert.NotNull(form.ProfitMessage);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void StockStatusReflectsActiveLowAndOutOfStock()
    {
        ProductListItem Item(int stock, bool active) => new(1, 1, "Rau củ", "Mẫu", 10, null, stock, active, false);
        Xunit.Assert.Equal("Còn hàng", Item(5, true).StockStatus);
        Xunit.Assert.Equal("Sắp hết", Item(4, true).StockStatus);
        Xunit.Assert.Equal("Hết hàng", Item(0, true).StockStatus);
        Xunit.Assert.Equal("Ngừng bán", Item(10, false).StockStatus);
    }
}
