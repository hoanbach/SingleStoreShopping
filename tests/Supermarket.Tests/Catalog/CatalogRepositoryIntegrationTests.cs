using System.Data;
using Supermarket.Core.Enums;
using Supermarket.Core.Models;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Infrastructure.Data;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Catalog;

[Xunit.Collection("Catalog database integration")]
public sealed class CatalogRepositoryIntegrationTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task CrudStockAndImageRoundTripOnlyOnTestDatabase()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using (var guardConnection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken))
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, guardConnection.Database, ignoreCase: true);

        var categories = new CategoryRepository(() => factory);
        var products = new ProductRepository(() => factory);
        var unique = Guid.NewGuid().ToString("N");
        var categoryId = 0;
        var productId = 0;
        try
        {
            categoryId = await categories.AddAsync("M06 Test " + unique,
                Xunit.TestContext.Current.CancellationToken);
            Xunit.Assert.True(await categories.RenameAsync(categoryId, "M06 Đổi tên " + unique,
                Xunit.TestContext.Current.CancellationToken));

            var product = new Product
            {
                CategoryId = categoryId,
                Name = "M06 Test Product " + unique,
                Price = 8m,
                CostPrice = 10m,
                StockQuantity = 5,
                IsActive = true
            };
            productId = await products.AddAsync(product, Xunit.TestContext.Current.CancellationToken);
            product.ProductId = productId;
            Xunit.Assert.False(await categories.DeleteIfUnusedAsync(categoryId,
                Xunit.TestContext.Current.CancellationToken));

            var rows = await products.GetAllAsync(unique, categoryId, ProductStockFilter.InStock,
                Xunit.TestContext.Current.CancellationToken);
            var row = Xunit.Assert.Single(rows);
            Xunit.Assert.Equal(productId, row.ProductId);
            Xunit.Assert.False(row.HasImage);
            Xunit.Assert.Equal("M06 Đổi tên " + unique, row.CategoryName);
            Xunit.Assert.Equal(10m, row.CostPrice);

            // PNG 1x1 chỉ là dữ liệu kiểm thử lưu/đọc VARBINARY(MAX), không dùng làm asset ứng dụng.
            var image = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO6r2e0AAAAASUVORK5CYII=");
            product.ImageData = image;
            Xunit.Assert.True(await products.UpdateAsync(product, 5,
                Xunit.TestContext.Current.CancellationToken));
            var withImage = await products.GetByIdAsync(productId, Xunit.TestContext.Current.CancellationToken);
            Xunit.Assert.NotNull(withImage);
            Xunit.Assert.Equal(image, withImage.ImageData);
            Xunit.Assert.True(Xunit.Assert.Single(await products.GetAllAsync(unique, categoryId,
                ProductStockFilter.All, Xunit.TestContext.Current.CancellationToken)).HasImage);

            // Hai kết nối cùng kỳ vọng tồn = 5: chỉ một thao tác được phép ghi.
            var competing = await Task.WhenAll(
                products.SetStockAsync(productId, 5, 7, Xunit.TestContext.Current.CancellationToken),
                products.SetStockAsync(productId, 5, 8, Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.Equal(1, competing.Count(success => success));
            var committedStock = competing[0] ? 7 : 8;
            Xunit.Assert.False(await products.SetStockAsync(productId, 5, 9,
                Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.False(await products.UpdateAsync(product, 5,
                Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.True(await products.AdjustStockAsync(productId, -2,
                Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.False(await products.AdjustStockAsync(productId, -100,
                Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.Equal(committedStock - 2, (await products.GetByIdAsync(productId,
                Xunit.TestContext.Current.CancellationToken))!.StockQuantity);

            Xunit.Assert.True(await products.DiscontinueAsync(productId,
                Xunit.TestContext.Current.CancellationToken));
            Xunit.Assert.False((await products.GetByIdAsync(productId,
                Xunit.TestContext.Current.CancellationToken))!.IsActive);
            Xunit.Assert.False(await categories.DeleteIfUnusedAsync(categoryId,
                Xunit.TestContext.Current.CancellationToken));
            await DeleteOwnRowsAsync(factory, productId, 0);
            productId = 0;
            Xunit.Assert.True(await categories.DeleteIfUnusedAsync(categoryId,
                Xunit.TestContext.Current.CancellationToken));
            categoryId = 0;
        }
        finally
        {
            // Chỉ dọn đúng hai row do test này tạo; không đụng sản phẩm/danh mục seed.
            await DeleteOwnRowsAsync(factory, productId, categoryId);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task CatalogReadMapsMigratedColumnsAndFiltersWithoutMutatingData()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var categories = await new CategoryRepository(() => factory)
            .GetAllAsync(Xunit.TestContext.Current.CancellationToken);
        var products = new ProductRepository(() => factory);
        var all = await products.GetAllAsync(null, null, ProductStockFilter.All,
            Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.NotEmpty(categories);
        Xunit.Assert.NotEmpty(all);
        Xunit.Assert.All(all, item =>
        {
            Xunit.Assert.Contains(categories, category => category.CategoryId == item.CategoryId);
            Xunit.Assert.True(item.Price >= 0);
            Xunit.Assert.True(item.CostPrice is null or >= 0);
            Xunit.Assert.True(item.StockQuantity >= 0);
        });

        var selected = all[0];
        var detail = await products.GetByIdAsync(selected.ProductId,
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.NotNull(detail);
        Xunit.Assert.Equal(selected.Name, detail.Name);
        Xunit.Assert.Equal(selected.CostPrice, detail.CostPrice);
        Xunit.Assert.Equal(selected.HasImage, detail.ImageData is not null);

        var filtered = await products.GetAllAsync(selected.Name, selected.CategoryId,
            ProductStockFilter.All, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Contains(filtered, item => item.ProductId == selected.ProductId);

        var inStock = await products.GetAllAsync(null, null, ProductStockFilter.InStock,
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.All(inStock, item => Xunit.Assert.True(item.StockQuantity >= 5));
        var lowStock = await products.GetAllAsync(null, null, ProductStockFilter.LowStock,
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.All(lowStock, item => Xunit.Assert.InRange(item.StockQuantity, 1, 4));
        var outOfStock = await products.GetAllAsync(null, null, ProductStockFilter.OutOfStock,
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.All(outOfStock, item => Xunit.Assert.Equal(0, item.StockQuantity));
    }

    private static async Task DeleteOwnRowsAsync(SqlConnectionFactory factory, int productId, int categoryId)
    {
        if (productId == 0 && categoryId == 0) return;
        await using var connection = await factory.OpenConnectionAsync();
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.Products WHERE ProductId=@ProductId; " +
                              "DELETE FROM dbo.Categories WHERE CategoryId=@CategoryId";
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId;
        await command.ExecuteNonQueryAsync();
    }
}
