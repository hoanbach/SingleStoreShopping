using System.Data;
using Supermarket.Core.Models;
using Supermarket.Core.Exceptions;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Customer;

#pragma warning disable xUnit1051 // Cleanup phải hoàn thành cả khi token test đã hủy; test SQL chỉ chạy trên DB test có guard.

[Xunit.Collection("Catalog database integration")]
public sealed class CustomerCatalogIntegrationTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task ShoppingFiltersInactiveAndCartIsPersistentIsolatedAndDoesNotChangeStock()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using (var guard = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken))
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, guard.Database, ignoreCase: true);
        var categories = new CategoryRepository(() => factory);
        var products = new ProductRepository(() => factory);
        var cart = new CartRepository(() => factory);
        var unique = Guid.NewGuid().ToString("N");
        var categoryId = 0;
        var availableId = 0;
        var emptyId = 0;
        var inactiveId = 0;
        var userA = 0;
        var userB = 0;
        try
        {
            categoryId = await categories.AddAsync("M07 " + unique);
            availableId = await products.AddAsync(new Product
            {
                CategoryId = categoryId, Name = "Cam M07 " + unique, Price = 15m,
                CostPrice = 10m, StockQuantity = 20, IsActive = true
            });
            emptyId = await products.AddAsync(new Product
            {
                CategoryId = categoryId, Name = "Bưởi M07 " + unique, Price = 20m,
                CostPrice = 12m, StockQuantity = 0, IsActive = true
            });
            inactiveId = await products.AddAsync(new Product
            {
                CategoryId = categoryId, Name = "Dưa M07 " + unique, Price = 25m,
                CostPrice = 15m, StockQuantity = 10, IsActive = false
            });
            userA = await CreateUserAsync(factory, "m07a_" + unique);
            userB = await CreateUserAsync(factory, "m07b_" + unique);

            var visible = await products.GetForShoppingAsync(unique, categoryId);
            Xunit.Assert.Equal(2, visible.Count);
            Xunit.Assert.Contains(visible, product => product.ProductId == availableId && product.CanAddToCart);
            Xunit.Assert.Contains(visible, product => product.ProductId == emptyId && !product.CanAddToCart);
            Xunit.Assert.DoesNotContain(visible, product => product.ProductId == inactiveId);
            Xunit.Assert.Null(await products.GetShoppingDetailAsync(inactiveId));
            Xunit.Assert.Equal(availableId, (await products.GetShoppingDetailAsync(availableId))?.ProductId);
            Xunit.Assert.Single(await products.GetForShoppingAsync("Cam M07 " + unique, categoryId));
            Xunit.Assert.Empty(await products.GetForShoppingAsync("Không có " + unique, categoryId));
            Xunit.Assert.Empty(await products.GetForShoppingAsync("%", categoryId));

            await cart.AddAsync(userA, availableId, 1);
            await Task.WhenAll(cart.AddAsync(userA, availableId, 2), cart.AddAsync(userA, availableId, 1));
            var line = Xunit.Assert.Single(await new CartRepository(() => factory).GetLinesAsync(userA));
            Xunit.Assert.Equal(4, line.Quantity);
            Xunit.Assert.Equal(60m, line.LineTotal);
            Xunit.Assert.Empty(await cart.GetLinesAsync(userB));
            await cart.AddAsync(userB, availableId, 1);
            Xunit.Assert.Equal(1, Xunit.Assert.Single(await cart.GetLinesAsync(userB)).Quantity);
            Xunit.Assert.Equal(4, Xunit.Assert.Single(await cart.GetLinesAsync(userA)).Quantity);
            Xunit.Assert.Equal(20, (await products.GetByIdAsync(availableId))!.StockQuantity);
            await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => cart.AddAsync(userA, emptyId, 1));
            await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => cart.AddAsync(userA, inactiveId, 1));
            await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => cart.AddAsync(userA, availableId, 30));
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.SetQuantityAsync(userB, line.CartItemId, 1, 4));
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.RemoveAsync(userB, line.CartItemId, 4));
            await cart.SetQuantityAsync(userA, line.CartItemId, 5, 4);
            Xunit.Assert.Equal(5, Xunit.Assert.Single(await cart.GetLinesAsync(userA)).Quantity);
            await cart.RemoveAsync(userA, line.CartItemId, 5);
            Xunit.Assert.Empty(await cart.GetLinesAsync(userA));
        }
        finally
        {
            await DeleteOwnRowsAsync(factory, userA, userB, availableId, emptyId, inactiveId, categoryId);
        }
    }

    private static async Task<int> CreateUserAsync(SqlConnectionFactory factory, string username)
    {
        await using var connection = await factory.OpenConnectionAsync();
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.Users(Username,PasswordHash,FullName,Role) " +
                              "OUTPUT INSERTED.UserId VALUES(@Username,N'M07 test only',N'M07 Test',N'Customer')";
        command.Parameters.Add("@Username", SqlDbType.NVarChar, 50).Value = username;
        return (int)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException("Không tạo được user test."));
    }

    private static async Task DeleteOwnRowsAsync(SqlConnectionFactory factory, int userA, int userB,
        int availableId, int emptyId, int inactiveId, int categoryId)
    {
        await using var connection = await factory.OpenConnectionAsync();
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE ci FROM dbo.CartItems ci JOIN dbo.Carts c ON c.CartId=ci.CartId " +
                              "WHERE c.UserId IN (@UserA,@UserB); " +
                              "DELETE FROM dbo.Carts WHERE UserId IN (@UserA,@UserB); " +
                              "DELETE FROM dbo.Users WHERE UserId IN (@UserA,@UserB); " +
                              "DELETE FROM dbo.Products WHERE ProductId IN (@Available,@Empty,@Inactive); " +
                              "DELETE FROM dbo.Categories WHERE CategoryId=@CategoryId";
        command.Parameters.Add("@UserA", SqlDbType.Int).Value = userA;
        command.Parameters.Add("@UserB", SqlDbType.Int).Value = userB;
        command.Parameters.Add("@Available", SqlDbType.Int).Value = availableId;
        command.Parameters.Add("@Empty", SqlDbType.Int).Value = emptyId;
        command.Parameters.Add("@Inactive", SqlDbType.Int).Value = inactiveId;
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId;
        await command.ExecuteNonQueryAsync();
    }
}
