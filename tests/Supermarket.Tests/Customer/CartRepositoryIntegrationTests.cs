using System.Data;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Models;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Customer;

[Xunit.Collection("Catalog database integration")]
public sealed class CartRepositoryIntegrationTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task CompareQuantityRejectsStaleWritesAndCartReadsCurrentProductState()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var products = new ProductRepository(() => factory);
        var categories = new CategoryRepository(() => factory);
        var cart = new CartRepository(() => factory);
        var suffix = Guid.NewGuid().ToString("N");
        var categoryId = 0; var productId = 0; var userA = 0; var userB = 0;
        var token = Xunit.TestContext.Current.CancellationToken;
        try
        {
            categoryId = await categories.AddAsync("M08 " + suffix, token);
            var product = new Product { CategoryId = categoryId, Name = "M08 " + suffix, Price = 15m,
                CostPrice = 10m, StockQuantity = 10, IsActive = true, ImageData = [1, 2, 3] };
            productId = await products.AddAsync(product, token); product.ProductId = productId;
            await using (var connection = await factory.OpenConnectionAsync(token))
            {
                Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
                await using var create = connection.CreateCommand();
                create.CommandText = "INSERT dbo.Users(Username,PasswordHash,FullName,Role) OUTPUT INSERTED.UserId " +
                                     "VALUES(@Username,N'fixture only',N'M08 Test',N'Customer')";
                create.Parameters.Add("@Username", SqlDbType.NVarChar, 50).Value = "m08a_" + suffix;
                userA = (int)(await create.ExecuteScalarAsync(token))!;
                create.Parameters["@Username"].Value = "m08b_" + suffix;
                userB = (int)(await create.ExecuteScalarAsync(token))!;
            }
            await cart.AddAsync(userA, productId, 2, token);
            var line = Xunit.Assert.Single(await cart.GetLinesAsync(userA, token));
            Xunit.Assert.Equal(product.ImageData, line.ImageData);
            async Task<bool> Attempt(int quantity)
            {
                try { await new CartRepository(() => factory).SetQuantityAsync(userA, line.CartItemId, quantity, 2, token); return true; }
                catch (CartUpdateException) { return false; }
            }
            var competing = await Task.WhenAll(Attempt(3), Attempt(4));
            Xunit.Assert.Equal(1, competing.Count(success => success));
            var fresh = Xunit.Assert.Single(await new CartRepository(() => factory).GetLinesAsync(userA, token));
            var committedQuantity = competing[0] ? 3 : 4;
            Xunit.Assert.Equal(committedQuantity, fresh.Quantity);
            var session = new UserSession();
            session.SetUser(new SessionUser(userA, "m08a_" + suffix, "A", UserRole.Customer));
            Xunit.Assert.Single(await new CartService(new CartRepository(() => factory), session).GetLinesAsync(token));
            session.Clear(); session.SetUser(new SessionUser(userB, "m08b_" + suffix, "B", UserRole.Customer));
            Xunit.Assert.Empty(await new CartService(new CartRepository(() => factory), session).GetLinesAsync(token));
            session.Clear(); session.SetUser(new SessionUser(userA, "m08a_" + suffix, "A", UserRole.Customer));
            Xunit.Assert.Equal(committedQuantity, Xunit.Assert.Single(await new CartService(new CartRepository(() => factory), session).GetLinesAsync(token)).Quantity);
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.RemoveAsync(userA, line.CartItemId, 2, token));
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.SetQuantityAsync(userB, line.CartItemId, 1, committedQuantity, token));
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.RemoveAsync(userB, line.CartItemId, committedQuantity, token));
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.SetQuantityAsync(userA, line.CartItemId, 11, committedQuantity, token));
            Xunit.Assert.Equal(10, (await products.GetByIdAsync(productId, token))!.StockQuantity);
            Xunit.Assert.Empty(await cart.GetLinesAsync(userB, token));

            product.Price = 17m; product.StockQuantity = committedQuantity - 1;
            Xunit.Assert.True(await products.UpdateAsync(product, 10, token));
            fresh = Xunit.Assert.Single(await cart.GetLinesAsync(userA, token));
            Xunit.Assert.Equal(17m, fresh.UnitPrice); Xunit.Assert.Equal(committedQuantity, fresh.Quantity);
            Xunit.Assert.False(fresh.IsAvailable);
            await cart.SetQuantityAsync(userA, line.CartItemId, product.StockQuantity, committedQuantity, token);
            Xunit.Assert.True(await products.DiscontinueAsync(productId, token));
            Xunit.Assert.False(Xunit.Assert.Single(await cart.GetLinesAsync(userA, token)).IsActive);
            await Xunit.Assert.ThrowsAsync<CartUpdateException>(() => cart.SetQuantityAsync(userA, line.CartItemId, 1, product.StockQuantity, token));
            await cart.RemoveAsync(userA, line.CartItemId, product.StockQuantity, token);
            Xunit.Assert.Empty(await cart.GetLinesAsync(userA, token));
            Xunit.Assert.Equal(product.StockQuantity, (await products.GetByIdAsync(productId, token))!.StockQuantity);
            await using var verify = await factory.OpenConnectionAsync(token);
            await using var orders = verify.CreateCommand();
            orders.CommandText = "SELECT COUNT(*) FROM dbo.Orders WHERE UserId IN (@UserA,@UserB)";
            orders.Parameters.Add("@UserA", SqlDbType.Int).Value = userA;
            orders.Parameters.Add("@UserB", SqlDbType.Int).Value = userB;
            Xunit.Assert.Equal(0, (int)(await orders.ExecuteScalarAsync(token))!);
        }
        finally
        {
            // Dọn đúng các ID fixture; cleanup không phụ thuộc token test đã hủy.
            await using var cleanup = await factory.OpenConnectionAsync(CancellationToken.None);
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, cleanup.Database, ignoreCase: true);
            await using var command = cleanup.CreateCommand();
            command.CommandText = "DELETE ci FROM dbo.CartItems ci JOIN dbo.Carts c ON c.CartId=ci.CartId WHERE c.UserId IN (@A,@B); " +
                                  "DELETE dbo.Carts WHERE UserId IN (@A,@B); DELETE dbo.Users WHERE UserId IN (@A,@B); " +
                                  "DELETE dbo.Products WHERE ProductId=@ProductId; DELETE dbo.Categories WHERE CategoryId=@CategoryId";
            command.Parameters.Add("@A", SqlDbType.Int).Value = userA; command.Parameters.Add("@B", SqlDbType.Int).Value = userB;
            command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId; command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId;
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    [Xunit.Fact]
    public async Task InvalidQuantitiesAreRejectedBeforeOpeningAConnection()
    {
        var cart = new CartRepository(() => throw new InvalidOperationException("Không được mở SQL."));
        var token = Xunit.TestContext.Current.CancellationToken;
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cart.SetQuantityAsync(2, 1, 2, 0, token));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cart.SetQuantityAsync(2, 1, 0, 1, token));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cart.RemoveAsync(2, 1, 0, token));
    }
}
