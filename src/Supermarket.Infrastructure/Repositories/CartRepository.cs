using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Exceptions;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Infrastructure.Repositories;

public sealed class CartRepository : ICartRepository
{
    private readonly Func<SqlConnectionFactory> _connectionFactory;

    public CartRepository(Func<SqlConnectionFactory> connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<CartLine>> GetLinesAsync(int userId, CancellationToken cancellationToken = default)
    {
        ValidateId(userId, nameof(userId));
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ci.CartItemId,p.ProductId,p.Name,p.Price,ci.Quantity,p.StockQuantity,p.IsActive,p.ImageData " +
                              "FROM dbo.Carts c JOIN dbo.CartItems ci ON ci.CartId=c.CartId " +
                              "JOIN dbo.Products p ON p.ProductId=ci.ProductId " +
                              "WHERE c.UserId=@UserId ORDER BY ci.CartItemId";
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken)
            .ConfigureAwait(false);
        var lines = new List<CartLine>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            lines.Add(new CartLine(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
                reader.GetDecimal(3), reader.GetInt32(4), reader.GetInt32(5), reader.GetBoolean(6),
                reader.IsDBNull(7) ? null : reader.GetFieldValue<byte[]>(7)));
        return lines;
    }

    public async Task AddAsync(int userId, int productId, int quantity,
        CancellationToken cancellationToken = default)
    {
        ValidateId(userId, nameof(userId));
        ValidateId(productId, nameof(productId));
        ValidateId(quantity, nameof(quantity));
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,
            cancellationToken).ConfigureAwait(false);
        try
        {
            // Khóa giỏ và dòng trong cùng transaction để hai lần thêm đồng thời vẫn gộp thành một dòng.
            var cartId = await GetOrCreateCartIdAsync(connection, transaction, userId, cancellationToken)
                .ConfigureAwait(false);
            await using var productCommand = connection.CreateCommand();
            productCommand.Transaction = transaction;
            productCommand.CommandText = "SELECT StockQuantity FROM dbo.Products WITH (UPDLOCK,HOLDLOCK) " +
                                         "WHERE ProductId=@ProductId AND IsActive=1";
            productCommand.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
            var stockResult = await productCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (stockResult is null)
                throw new InvalidOperationException("Sản phẩm không còn kinh doanh.");
            var stock = (int)stockResult;

            await using var lineCommand = connection.CreateCommand();
            lineCommand.Transaction = transaction;
            lineCommand.CommandText = "SELECT Quantity FROM dbo.CartItems WITH (UPDLOCK,HOLDLOCK) " +
                                      "WHERE CartId=@CartId AND ProductId=@ProductId";
            lineCommand.Parameters.Add("@CartId", SqlDbType.Int).Value = cartId;
            lineCommand.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
            var currentResult = await lineCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            var current = currentResult is null ? 0 : (int)currentResult;
            if ((long)current + quantity > stock)
                throw new InvalidOperationException("Số lượng vượt tồn kho hiện tại.");

            await using var writeCommand = connection.CreateCommand();
            writeCommand.Transaction = transaction;
            writeCommand.Parameters.Add("@CartId", SqlDbType.Int).Value = cartId;
            writeCommand.Parameters.Add("@ProductId", SqlDbType.Int).Value = productId;
            writeCommand.Parameters.Add("@Quantity", SqlDbType.Int).Value = quantity;
            writeCommand.CommandText = currentResult is null
                ? "INSERT dbo.CartItems(CartId,ProductId,Quantity) VALUES(@CartId,@ProductId,@Quantity)"
                : "UPDATE dbo.CartItems SET Quantity=Quantity+@Quantity WHERE CartId=@CartId AND ProductId=@ProductId";
            if (await writeCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("Không thể cập nhật giỏ hàng.");
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    public async Task SetQuantityAsync(int userId, int cartItemId, int quantity, int expectedQuantity,
        CancellationToken cancellationToken = default)
    {
        ValidateId(userId, nameof(userId));
        ValidateId(cartItemId, nameof(cartItemId));
        ValidateId(quantity, nameof(quantity));
        ValidateId(expectedQuantity, nameof(expectedQuantity));
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE ci SET Quantity=@Quantity FROM dbo.CartItems ci " +
                              "JOIN dbo.Carts c ON c.CartId=ci.CartId " +
                              "JOIN dbo.Products p ON p.ProductId=ci.ProductId " +
                              "WHERE ci.CartItemId=@CartItemId AND c.UserId=@UserId AND ci.Quantity=@ExpectedQuantity " +
                              "AND p.IsActive=1 AND p.StockQuantity>=@Quantity";
        command.Parameters.Add("@Quantity", SqlDbType.Int).Value = quantity;
        command.Parameters.Add("@ExpectedQuantity", SqlDbType.Int).Value = expectedQuantity;
        command.Parameters.Add("@CartItemId", SqlDbType.Int).Value = cartItemId;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
            throw new CartUpdateException("Giỏ hàng hoặc tồn kho đã thay đổi, hoặc sản phẩm không còn kinh doanh. Vui lòng kiểm tra dữ liệu vừa tải lại.");
    }

    public async Task RemoveAsync(int userId, int cartItemId, int expectedQuantity, CancellationToken cancellationToken = default)
    {
        ValidateId(userId, nameof(userId));
        ValidateId(cartItemId, nameof(cartItemId));
        ValidateId(expectedQuantity, nameof(expectedQuantity));
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE ci FROM dbo.CartItems ci JOIN dbo.Carts c ON c.CartId=ci.CartId " +
                              "WHERE ci.CartItemId=@CartItemId AND c.UserId=@UserId AND ci.Quantity=@ExpectedQuantity";
        command.Parameters.Add("@ExpectedQuantity", SqlDbType.Int).Value = expectedQuantity;
        command.Parameters.Add("@CartItemId", SqlDbType.Int).Value = cartItemId;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
            throw new CartUpdateException("Dòng giỏ đã thay đổi hoặc không còn tồn tại. Vui lòng kiểm tra dữ liệu vừa tải lại.");
    }

    private static async Task<int> GetOrCreateCartIdAsync(SqlConnection connection, SqlTransaction transaction,
        int userId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT CartId FROM dbo.Carts WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@UserId";
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        var existing = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (existing is not null) return (int)existing;
        command.CommandText = "INSERT dbo.Carts(UserId) OUTPUT INSERTED.CartId VALUES(@UserId)";
        return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Không thể tạo giỏ hàng."));
    }

    private static void ValidateId(int value, string name)
    {
        if (value <= 0) throw new ArgumentOutOfRangeException(name);
    }
}
