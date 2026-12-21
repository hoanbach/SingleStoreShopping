using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Outbox;

namespace Supermarket.Infrastructure.Repositories;

public sealed class OrderRepository : IOrderRepository
{
    private const string DefaultOutboxEnvironment = "development";
    private const int AdminAccessDenied = 51010;
    private const string RequireAdminSql = """
        IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND Role=N'Admin')
            THROW 51010, N'Admin access required.', 1;
        """;
    private readonly Func<SqlConnectionFactory> _factory;
    private readonly OutboxSqlWriter _outboxWriter;
    private readonly Action<CheckoutWriteStage>? _checkpoint;
    private readonly Action<StatusWriteStage>? _statusCheckpoint;
    private readonly Func<DateTime> _utcNow;

    public OrderRepository(Func<SqlConnectionFactory> factory, OutboxSqlWriter outboxWriter)
        : this(factory, outboxWriter, null, null, null) { }

    public OrderRepository(Func<SqlConnectionFactory> factory)
        : this(factory, new OutboxSqlWriter(DefaultOutboxEnvironment), null, null, null) { }

    // Chỉ Test Project dùng checkpoint để gây lỗi giữa transaction/giả lập mất phản hồi COMMIT.
    internal OrderRepository(Func<SqlConnectionFactory> factory, Action<CheckoutWriteStage>? checkpoint)
        : this(factory, new OutboxSqlWriter(DefaultOutboxEnvironment), checkpoint, null, null) { }

    internal OrderRepository(
        Func<SqlConnectionFactory> factory,
        OutboxSqlWriter outboxWriter,
        Action<CheckoutWriteStage>? checkpoint = null,
        Action<StatusWriteStage>? statusCheckpoint = null,
        Func<DateTime>? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(outboxWriter);
        _factory = factory;
        _outboxWriter = outboxWriter;
        _checkpoint = checkpoint;
        _statusCheckpoint = statusCheckpoint;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public async Task<OrderReceipt> PlaceAsync(int userId, CheckoutQuote quote, Action<int> identityKnown,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(identityKnown);
        if (userId <= 0 || quote.Customer.UserId != userId || quote.Customer.Role != UserRole.Customer)
            throw new UnauthorizedAccessException("Giỏ xác nhận không thuộc Customer hiện tại.");
        if (!quote.CanOrder || quote.Lines.Any(l => l.CartItemId <= 0 || l.ProductId <= 0) ||
            quote.Lines.Select(l => l.ProductId).Distinct().Count() != quote.Lines.Count)
            throw new CheckoutReviewException("Giỏ hàng không đủ điều kiện đặt hàng.");
        var expected = quote.Lines.OrderBy(l => l.ProductId).ToArray();
        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,
            cancellationToken).ConfigureAwait(false);
        var commitStarted = false;
        var orderId = 0;
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            command.CommandText = "SELECT FullName FROM dbo.Users WITH (HOLDLOCK) WHERE UserId=@UserId AND Role=N'Customer'";
            var name = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string
                ?? throw new UnauthorizedAccessException("Tài khoản không có quyền đặt hàng.");
            command.CommandText = "SELECT CartId FROM dbo.Carts WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@UserId";
            var cartId = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as int?
                ?? throw new CheckoutReviewException("Giỏ hàng không còn tồn tại. Vui lòng xem lại.");
            command.Parameters.Add("@CartId", SqlDbType.Int).Value = cartId;
            command.CommandText = "SELECT CartItemId,ProductId,Quantity FROM dbo.CartItems WITH (UPDLOCK,HOLDLOCK) " +
                                  "WHERE CartId=@CartId ORDER BY ProductId";
            var actual = new List<(int Id, int Product, int Quantity)>();
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    actual.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)));
            if (actual.Count != expected.Length || actual.Where((row, i) => row.Id != expected[i].CartItemId ||
                    row.Product != expected[i].ProductId || row.Quantity != expected[i].Quantity).Any())
                throw new CheckoutReviewException("Nội dung giỏ hàng đã thay đổi. Hãy xem lại trước khi xác nhận mới.");

            // Khóa sản phẩm theo ID tăng dần, đọc lại giá/tồn ngay trong transaction, không dùng dữ liệu UI để ghi đơn.
            var snapshots = new List<OrderReceiptLine>();
            foreach (var line in expected)
            {
                command.Parameters.Clear();
                command.Parameters.Add("@ProductId", SqlDbType.Int).Value = line.ProductId;
                command.CommandText = "SELECT Name,Price,StockQuantity,IsActive FROM dbo.Products WITH (UPDLOCK,HOLDLOCK) WHERE ProductId=@ProductId";
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    throw new CheckoutReviewException("Sản phẩm không còn tồn tại. Hãy xem lại giỏ hàng.");
                if (!reader.GetBoolean(3) || reader.GetInt32(2) < line.Quantity)
                    throw new CheckoutReviewException("Sản phẩm ngừng kinh doanh hoặc không đủ tồn kho. Giỏ hàng được giữ nguyên.");
                if (reader.GetDecimal(1) != line.UnitPrice || reader.GetInt32(2) != line.StockQuantity || reader.GetString(0) != line.ProductName)
                    throw new CheckoutReviewException("Giá, tồn kho hoặc thông tin sản phẩm đã thay đổi. Hãy xem lại trước khi xác nhận mới.");
                snapshots.Add(new(line.ProductId, reader.GetString(0), reader.GetDecimal(1), line.Quantity));
            }
            var total = snapshots.Sum(l => l.LineTotal);
            if (total > 9999999999999999.99m) throw new CheckoutReviewException("Tổng tiền vượt giới hạn lưu trữ.");
            command.Parameters.Clear();
            command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            var amount = command.Parameters.Add("@Total", SqlDbType.Decimal); amount.Precision = 18; amount.Scale = 2; amount.Value = total;
            command.CommandText = "INSERT dbo.Orders(UserId,TotalAmount,Status,PaymentStatus) " +
                                  "OUTPUT INSERTED.OrderId,INSERTED.OrderDate VALUES(@UserId,@Total,N'Pending',N'Paid')";
            DateTime orderDate;
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) throw new InvalidOperationException("Không nhận được mã đơn.");
                orderId = reader.GetInt32(0); orderDate = reader.GetDateTime(1);
            }
            identityKnown(orderId);
            _checkpoint?.Invoke(CheckoutWriteStage.AfterOrderInserted);
            for (var i = 0; i < snapshots.Count; i++)
            {
                var line = snapshots[i];
                command.Parameters.Clear();
                command.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
                command.Parameters.Add("@ProductId", SqlDbType.Int).Value = line.ProductId;
                command.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = line.ProductName;
                var price = command.Parameters.Add("@Price", SqlDbType.Decimal); price.Precision = 18; price.Scale = 2; price.Value = line.UnitPrice;
                command.Parameters.Add("@Quantity", SqlDbType.Int).Value = line.Quantity;
                command.CommandText = "INSERT dbo.OrderItems(OrderId,ProductId,ProductNameSnapshot,UnitPrice,Quantity) " +
                                      "VALUES(@OrderId,@ProductId,@Name,@Price,@Quantity)";
                if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                    throw new InvalidOperationException("Không ghi được chi tiết đơn.");
                command.Parameters.Add("@Stock", SqlDbType.Int).Value = expected[i].StockQuantity;
                command.CommandText = "UPDATE dbo.Products SET StockQuantity=StockQuantity-@Quantity " +
                                      "WHERE ProductId=@ProductId AND IsActive=1 AND Price=@Price " +
                                      "AND StockQuantity=@Stock AND StockQuantity>=@Quantity";
                if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                    throw new CheckoutReviewException("Tồn kho đã thay đổi. Chưa tạo đơn hàng.");
                if (i == 0) _checkpoint?.Invoke(CheckoutWriteStage.AfterFirstStockUpdate);
            }
            foreach (var line in expected)
            {
                command.Parameters.Clear();
                command.Parameters.Add("@CartId", SqlDbType.Int).Value = cartId;
                command.Parameters.Add("@ItemId", SqlDbType.Int).Value = line.CartItemId;
                command.Parameters.Add("@ProductId", SqlDbType.Int).Value = line.ProductId;
                command.Parameters.Add("@Quantity", SqlDbType.Int).Value = line.Quantity;
                command.CommandText = "DELETE dbo.CartItems WHERE CartItemId=@ItemId AND CartId=@CartId AND ProductId=@ProductId AND Quantity=@Quantity";
                if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                    throw new CheckoutReviewException("Giỏ hàng đã thay đổi. Chưa tạo đơn hàng.");
            }
            var itemCountLong = snapshots.Sum(l => (long)l.Quantity);
            if (itemCountLong <= 0 || itemCountLong > int.MaxValue)
                throw new CheckoutReviewException("Tổng số lượng sản phẩm vượt giới hạn hợp lệ.");
            _checkpoint?.Invoke(CheckoutWriteStage.BeforeOutboxWrite);
            // Ghi OrderCreated vào dbo.OutboxMessages trong cùng transaction; lỗi ở đây sẽ rollback toàn bộ đơn/tồn/giỏ.
            var createdEvent = new OrderCreatedEvent(orderId, nameof(OrderStatus.Pending), total, (int)itemCountLong, _utcNow());
            var envelope = IntegrationEventEnvelope.CreateOrderCreated(createdEvent);
            await _outboxWriter.WriteAsync(connection, transaction, envelope, cancellationToken).ConfigureAwait(false);
            _checkpoint?.Invoke(CheckoutWriteStage.BeforeCommit);
            cancellationToken.ThrowIfCancellationRequested();
            // Một khi gửi COMMIT, token UI không quyết định kết quả SQL; lỗi phản hồi phải đối soát theo OrderId đã biết.
            commitStarted = true;
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            _checkpoint?.Invoke(CheckoutWriteStage.AfterCommit);
            return new(orderId, userId, name, orderDate, total, OrderStatus.Pending, "Paid", snapshots.AsReadOnly());
        }
        catch (Exception error)
        {
            if (commitStarted) throw new CheckoutCommitException(orderId, error);
            try { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); }
            catch (Exception rollbackError) { throw new AggregateException("Không xác nhận được rollback; COMMIT chưa được gửi.", error, rollbackError); }
            throw;
        }
    }

    public async Task<IReadOnlyList<OrderSummary>> ListForCustomerAsync(int userId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        // Danh sách chỉ đọc thông tin đơn đã commit, không tải ảnh hoặc chi tiết từng sản phẩm.
        command.CommandText = """
            SELECT o.OrderId, o.OrderDate, o.TotalAmount, o.Status,
                   (SELECT COUNT(*) FROM dbo.OrderItems oi WHERE oi.OrderId = o.OrderId) AS LineCount
            FROM dbo.Orders o
            JOIN dbo.Users u ON u.UserId = o.UserId
            WHERE o.UserId = @UserId AND u.Role = N'Customer'
            ORDER BY o.OrderDate DESC, o.OrderId DESC;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var orders = new List<OrderSummary>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            orders.Add(new OrderSummary(reader.GetInt32(0), reader.GetDateTime(1), reader.GetDecimal(2),
                ReadStatus(reader.GetString(3)), reader.GetInt32(4)));
        }
        return orders.AsReadOnly();
    }

    public async Task<IReadOnlyList<OrderSummary>> ListForAdminAsync(int adminId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(adminId);
        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = adminId;
        command.CommandText = RequireAdminSql + """

            SELECT o.OrderId,o.OrderDate,o.TotalAmount,o.Status,
                   (SELECT COUNT(*) FROM dbo.OrderItems oi WHERE oi.OrderId=o.OrderId),u.FullName
            FROM dbo.Orders o JOIN dbo.Users u ON u.UserId=o.UserId
            WHERE EXISTS (SELECT 1 FROM dbo.Users actor WHERE actor.UserId=@UserId AND actor.Role=N'Admin')
            ORDER BY o.OrderDate DESC,o.OrderId DESC;
            """;
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var result = new List<OrderSummary>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                result.Add(new(reader.GetInt32(0), reader.GetDateTime(1), reader.GetDecimal(2),
                    ReadStatus(reader.GetString(3)), reader.GetInt32(4)) { CustomerName = reader.GetString(5) });
            }
            return result.AsReadOnly();
        }
        catch (SqlException error) when (error.Number == AdminAccessDenied)
        {
            throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý đơn hàng.");
        }
    }

    public async Task<bool> AdvanceStatusAsync(int adminId, int orderId, OrderStatus expectedStatus,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(adminId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(orderId);
        var next = OrderService.NextStatus(expectedStatus);
        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.Parameters.Add("@UserId", SqlDbType.Int).Value = adminId;
            command.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
            command.Parameters.Add("@Expected", SqlDbType.NVarChar, 20).Value = WriteStatus(expectedStatus);
            command.Parameters.Add("@Next", SqlDbType.NVarChar, 20).Value = WriteStatus(next);
            // Một UPDATE kiểm tra cả trạng thái kỳ vọng và quyền tại thời điểm ghi. Không tự thử lại bước mới.
            command.CommandText = """
                SET NOCOUNT ON;
                UPDATE dbo.Orders SET Status=@Next
                WHERE OrderId=@OrderId AND Status=@Expected
                  AND EXISTS (SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND Role=N'Admin');
                DECLARE @Updated INT=@@ROWCOUNT;
                IF @Updated=0 AND NOT EXISTS (SELECT 1 FROM dbo.Users WHERE UserId=@UserId AND Role=N'Admin')
                    THROW 51010, N'Admin access required.', 1;
                SELECT @Updated;
                """;
            var updated = (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))! == 1;
            if (!updated)
            {
                await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
                return false;
            }

            _statusCheckpoint?.Invoke(StatusWriteStage.BeforeOutboxWrite);
            // Chỉ ghi OrderStatusChanged khi trạng thái thực sự thay đổi và nằm trong cùng transaction với UPDATE dbo.Orders.
            var statusEvent = new OrderStatusChangedEvent(orderId, WriteStatus(expectedStatus), WriteStatus(next), _utcNow());
            var envelope = IntegrationEventEnvelope.CreateOrderStatusChanged(statusEvent);
            await _outboxWriter.WriteAsync(connection, transaction, envelope, cancellationToken).ConfigureAwait(false);
            _statusCheckpoint?.Invoke(StatusWriteStage.BeforeCommit);
            cancellationToken.ThrowIfCancellationRequested();
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (SqlException error) when (error.Number == AdminAccessDenied)
        {
            try { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
            throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý đơn hàng.");
        }
        catch
        {
            try { await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false); } catch { }
            throw;
        }
    }

    public Task<OrderReceipt?> FindForAdminAsync(int adminId, int orderId, CancellationToken cancellationToken = default) =>
        ReadReceiptAsync(orderId, adminId, true, true, cancellationToken);

    public Task<OrderReceipt?> FindAsync(int orderId, int userId, CancellationToken cancellationToken = default,
        bool includeImages = false) => ReadReceiptAsync(orderId, userId, false, includeImages, cancellationToken);

    private async Task<OrderReceipt?> ReadReceiptAsync(int orderId, int userId, bool forAdmin, bool includeImages,
        CancellationToken cancellationToken)
    {
        if (orderId <= 0 || userId <= 0) throw new ArgumentOutOfRangeException(nameof(orderId));
        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        // Chỉ tải ảnh cho trang chi tiết, kể cả khi sản phẩm đã ngừng bán. Đối soát commit không cần join Products.
        var access = forAdmin
            ? "EXISTS (SELECT 1 FROM dbo.Users actor WHERE actor.UserId=@UserId AND actor.Role=N'Admin')"
            : "o.UserId=@UserId AND u.Role=N'Customer'";
        var itemsSql = includeImages
            ? "SELECT oi.ProductId,oi.ProductNameSnapshot,oi.UnitPrice,oi.Quantity,p.ImageData FROM dbo.OrderItems oi " +
              "JOIN dbo.Orders o ON o.OrderId=oi.OrderId JOIN dbo.Users u ON u.UserId=o.UserId " +
              "LEFT JOIN dbo.Products p ON p.ProductId=oi.ProductId " +
              "WHERE o.OrderId=@OrderId AND " + access + " ORDER BY oi.ProductId"
            : "SELECT oi.ProductId,oi.ProductNameSnapshot,oi.UnitPrice,oi.Quantity,CAST(NULL AS VARBINARY(MAX)) FROM dbo.OrderItems oi " +
              "JOIN dbo.Orders o ON o.OrderId=oi.OrderId JOIN dbo.Users u ON u.UserId=o.UserId " +
              "WHERE o.OrderId=@OrderId AND " + access + " ORDER BY oi.ProductId";
        // Không NOLOCK: đối soát phải đợi transaction cũ kết thúc, không đọc một Order chưa commit.
        command.CommandText = (forAdmin ? RequireAdminSql : "") +
                              "SELECT o.OrderDate,o.TotalAmount,o.Status,o.PaymentStatus,u.FullName,o.UserId " +
                              "FROM dbo.Orders o JOIN dbo.Users u ON u.UserId=o.UserId " +
                              "WHERE o.OrderId=@OrderId AND " + access + "; " +
                              itemsSql;
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
            var date = reader.GetDateTime(0); var total = reader.GetDecimal(1);
            var status = ReadStatus(reader.GetString(2));
            var payment = reader.GetString(3); var name = reader.GetString(4); var ownerId = reader.GetInt32(5);
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            var lines = new List<OrderReceiptLine>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                lines.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetDecimal(2), reader.GetInt32(3))
                {
                    ImageData = reader.IsDBNull(4) ? null : reader.GetFieldValue<byte[]>(4)
                });
            if (lines.Count == 0 || lines.Sum(l => l.LineTotal) != total || payment != "Paid")
                throw new InvalidOperationException("Chưa xác minh được tính toàn vẹn đơn hàng.");
            return new(orderId, ownerId, name, date, total, status, payment, lines.AsReadOnly());
        }
        catch (SqlException error) when (error.Number == AdminAccessDenied)
        {
            throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý đơn hàng.");
        }
    }

    private static string WriteStatus(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Pending",
        OrderStatus.Confirmed => "Confirmed",
        OrderStatus.Completed => "Completed",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    private static OrderStatus ReadStatus(string status) => status switch
    {
        "Pending" => OrderStatus.Pending,
        "Confirmed" => OrderStatus.Confirmed,
        "Completed" => OrderStatus.Completed,
        _ => throw new InvalidOperationException("Trạng thái đơn không hợp lệ.")
    };
}

internal enum CheckoutWriteStage { AfterOrderInserted, AfterFirstStockUpdate, BeforeOutboxWrite, BeforeCommit, AfterCommit }

internal enum StatusWriteStage { BeforeOutboxWrite, BeforeCommit }
