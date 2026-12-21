using Microsoft.Data.SqlClient;

namespace Supermarket.Infrastructure.Data;

public sealed class SqlConnectionFactory
{
    private readonly string _connectionString;

    public string DatabaseName { get; }

    public SqlConnectionFactory(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("Thiếu connection string SQL Server.", nameof(connectionString));
        }

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            // Không đưa giá trị cấu hình vào thông báo lỗi vì có thể chứa mật khẩu.
            throw new ArgumentException("Connection string SQL Server không hợp lệ.", nameof(connectionString));
        }

        if (string.IsNullOrWhiteSpace(builder.DataSource) || string.IsNullOrWhiteSpace(builder.InitialCatalog))
        {
            throw new ArgumentException("Connection string phải có Server và Database.", nameof(connectionString));
        }

        DatabaseName = builder.InitialCatalog;
        _connectionString = builder.ConnectionString;
    }

    public static SqlConnectionFactory FromEnvironment(string variableName)
    {
        var value = Environment.GetEnvironmentVariable(variableName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Thiếu biến môi trường {variableName} cho kết nối SQL Server.");
        }

        return new SqlConnectionFactory(value);
    }

    public async Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
