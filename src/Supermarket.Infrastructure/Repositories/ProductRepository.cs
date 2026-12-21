using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Infrastructure.Repositories;

public sealed class ProductRepository : IProductRepository
{
    private readonly Func<SqlConnectionFactory> _connectionFactory;

    public ProductRepository(Func<SqlConnectionFactory> connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
        ProductStockFilter stockFilter, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = CreateListCommand(connection, search, categoryId, stockFilter);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var products = new List<ProductListItem>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            products.Add(new ProductListItem(
                reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3),
                reader.GetDecimal(4), reader.IsDBNull(5) ? null : reader.GetDecimal(5),
                reader.GetInt32(6), reader.GetBoolean(7), reader.GetBoolean(8)));
        }

        return products;
    }

    public async Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default)
    {
        ValidateId(productId, nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ProductId, CategoryId, Name, Price, CostPrice, StockQuantity, IsActive, ImageData " +
                              "FROM dbo.Products WHERE ProductId = @ProductId";
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken)
            .ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        return new Product
        {
            ProductId = reader.GetInt32(0),
            CategoryId = reader.GetInt32(1),
            Name = reader.GetString(2),
            Price = reader.GetDecimal(3),
            CostPrice = reader.IsDBNull(4) ? null : reader.GetDecimal(4),
            StockQuantity = reader.GetInt32(5),
            IsActive = reader.GetBoolean(6),
            ImageData = reader.IsDBNull(7) ? null : reader.GetFieldValue<byte[]>(7)
        };
    }

    public async Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
        CancellationToken cancellationToken = default)
    {
        if (search?.Length > 150) throw new ArgumentException("Từ khóa tối đa 150 ký tự.", nameof(search));
        if (categoryId is <= 0) throw new ArgumentOutOfRangeException(nameof(categoryId));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        // Không đọc CostPrice cho màn hình Customer; chỉ tải ảnh của tập sản phẩm đã lọc.
        command.CommandText = "SELECT p.ProductId,p.CategoryId,c.Name,p.Name,p.Price,p.StockQuantity,p.ImageData " +
                              "FROM dbo.Products p JOIN dbo.Categories c ON c.CategoryId=p.CategoryId " +
                              "WHERE p.IsActive=1 AND (@CategoryId IS NULL OR p.CategoryId=@CategoryId) " +
                              "AND (@Search IS NULL OR p.Name LIKE N'%' + @Search + N'%' ESCAPE N'\\') " +
                              "ORDER BY p.ProductId DESC";
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId is null ? DBNull.Value : categoryId.Value;
        command.Parameters.Add("@Search", SqlDbType.NVarChar, 300).Value =
            string.IsNullOrWhiteSpace(search) ? DBNull.Value : EscapeLike(search.Trim());
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken)
            .ConfigureAwait(false);
        var products = new List<ShoppingProduct>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            products.Add(new ShoppingProduct(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
                reader.GetString(3), reader.GetDecimal(4), reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetFieldValue<byte[]>(6)));
        return products;
    }

    public async Task<ShoppingProduct?> GetShoppingDetailAsync(int productId,
        CancellationToken cancellationToken = default)
    {
        ValidateId(productId, nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT p.ProductId,p.CategoryId,c.Name,p.Name,p.Price,p.StockQuantity,p.ImageData " +
                              "FROM dbo.Products p JOIN dbo.Categories c ON c.CategoryId=p.CategoryId " +
                              "WHERE p.ProductId=@ProductId AND p.IsActive=1";
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken)
            .ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        return new ShoppingProduct(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
            reader.GetString(3), reader.GetDecimal(4), reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetFieldValue<byte[]>(6));
    }

    public async Task<int> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.Products(CategoryId, Name, Price, CostPrice, StockQuantity, IsActive, ImageData) " +
                              "OUTPUT INSERTED.ProductId VALUES(@CategoryId, @Name, @Price, @CostPrice, @StockQuantity, @IsActive, @ImageData)";
        AddProductParameters(command, product);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<bool> UpdateAsync(Product product, int expectedStockQuantity,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);
        ValidateId(product.ProductId, nameof(product.ProductId));
        if (expectedStockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(expectedStockQuantity));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        // StockQuantity kỳ vọng bảo vệ form cũ khỏi ghi đè thao tác kho mới.
        command.CommandText = "UPDATE dbo.Products SET CategoryId=@CategoryId, Name=@Name, Price=@Price, " +
                              "CostPrice=@CostPrice, StockQuantity=@StockQuantity, IsActive=@IsActive, ImageData=@ImageData " +
                              "WHERE ProductId=@ProductId AND StockQuantity=@ExpectedStockQuantity";
        AddProductParameters(command, product);
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = product.ProductId;
        command.Parameters.Add("@ExpectedStockQuantity", SqlDbType.Int).Value = expectedStockQuantity;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity,
        CancellationToken cancellationToken = default)
    {
        ValidateId(productId, nameof(productId));
        if (expectedStockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(expectedStockQuantity));
        if (newQuantity < 0) throw new ArgumentOutOfRangeException(nameof(newQuantity));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE dbo.Products SET StockQuantity=@NewQuantity " +
                              "WHERE ProductId=@ProductId AND StockQuantity=@ExpectedQuantity";
        command.Parameters.Add("@NewQuantity", SqlDbType.Int).Value = newQuantity;
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        command.Parameters.Add("@ExpectedQuantity", SqlDbType.Int).Value = expectedStockQuantity;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default)
    {
        ValidateId(productId, nameof(productId));
        if (delta == 0) throw new ArgumentOutOfRangeException(nameof(delta));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        // Tính bằng BIGINT trong điều kiện để tránh overflow INT trước khi UPDATE.
        command.CommandText = "UPDATE dbo.Products SET StockQuantity=StockQuantity+@Delta " +
                              "WHERE ProductId=@ProductId AND CAST(StockQuantity AS BIGINT)+CAST(@Delta AS BIGINT) " +
                              "BETWEEN 0 AND 2147483647";
        command.Parameters.Add("@Delta", SqlDbType.Int).Value = delta;
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default)
    {
        ValidateId(productId, nameof(productId));
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE dbo.Products SET IsActive=0 WHERE ProductId=@ProductId";
        command.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    internal static SqlCommand CreateListCommand(SqlConnection connection, string? search, int? categoryId,
        ProductStockFilter stockFilter)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (search?.Length > 150) throw new ArgumentException("Từ khóa tối đa 150 ký tự.", nameof(search));
        if (categoryId is <= 0) throw new ArgumentOutOfRangeException(nameof(categoryId));
        if (!Enum.IsDefined(stockFilter)) throw new ArgumentOutOfRangeException(nameof(stockFilter));

        var command = connection.CreateCommand();
        // Danh sách tuyệt đối không SELECT ImageData; chỉ lấy cờ có ảnh.
        command.CommandText = "SELECT p.ProductId, p.CategoryId, c.Name, p.Name, p.Price, p.CostPrice, " +
                              "p.StockQuantity, p.IsActive, CAST(CASE WHEN p.ImageData IS NULL THEN 0 ELSE 1 END AS BIT) " +
                              "FROM dbo.Products p JOIN dbo.Categories c ON c.CategoryId=p.CategoryId " +
                              "WHERE (@CategoryId IS NULL OR p.CategoryId=@CategoryId) " +
                              "AND (@Search IS NULL OR p.Name LIKE N'%' + @Search + N'%' ESCAPE N'\\') " +
                              "AND (@StockFilter=0 OR (@StockFilter=1 AND p.StockQuantity>=5) " +
                              "OR (@StockFilter=2 AND p.StockQuantity BETWEEN 1 AND 4) " +
                              "OR (@StockFilter=3 AND p.StockQuantity=0)) " +
                              "ORDER BY p.ProductId DESC";
        // Ký tự LIKE được escape có thể làm từ khóa 150 ký tự dài thành 300 ký tự.
        command.Parameters.Add("@Search", SqlDbType.NVarChar, 300).Value =
            string.IsNullOrWhiteSpace(search) ? DBNull.Value : EscapeLike(search.Trim());
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId is null ? DBNull.Value : categoryId.Value;
        command.Parameters.Add("@StockFilter", SqlDbType.Int).Value = (int)stockFilter;
        return command;
    }

    private static void AddProductParameters(SqlCommand command, Product product)
    {
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = product.CategoryId;
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = product.Name;
        var price = command.Parameters.Add("@Price", SqlDbType.Decimal);
        price.Precision = 18;
        price.Scale = 2;
        price.Value = product.Price;
        var cost = command.Parameters.Add("@CostPrice", SqlDbType.Decimal);
        cost.Precision = 18;
        cost.Scale = 2;
        cost.Value = product.CostPrice is null ? DBNull.Value : product.CostPrice.Value;
        command.Parameters.Add("@StockQuantity", SqlDbType.Int).Value = product.StockQuantity;
        command.Parameters.Add("@IsActive", SqlDbType.Bit).Value = product.IsActive;
        command.Parameters.Add("@ImageData", SqlDbType.VarBinary, -1).Value =
            product.ImageData is null ? DBNull.Value : product.ImageData;
    }

    private static string EscapeLike(string value) => value.Replace("\\", "\\\\")
        .Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    private static void ValidateId(int id, string name)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(name);
    }
}
