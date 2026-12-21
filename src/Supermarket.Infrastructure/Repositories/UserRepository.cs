using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Infrastructure.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly Func<SqlConnectionFactory> _connectionFactory;

    public UserRepository(Func<SqlConnectionFactory> connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        ValidateUsername(username);
        cancellationToken.ThrowIfCancellationRequested();

        // Chỉ lấy cấu hình khi truy vấn thật; mở ứng dụng không cần SQL Server sẵn sàng.
        var factory = _connectionFactory();
        await using var connection = await factory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = CreateLookupCommand(connection, username);
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken)
            .ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        return new User
        {
            UserId = reader.GetInt32(0),
            Username = reader.GetString(1),
            PasswordHash = reader.GetString(2),
            FullName = reader.GetString(3),
            Role = ParseRole(reader.GetString(4))
        };
    }

    internal static SqlCommand CreateLookupCommand(SqlConnection connection, string username)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ValidateUsername(username);

        var command = connection.CreateCommand();
        command.CommandText = "SELECT UserId, Username, PasswordHash, FullName, Role " +
                              "FROM dbo.Users WHERE Username = @Username";
        command.Parameters.Add("@Username", SqlDbType.NVarChar, 50).Value = username;
        return command;
    }

    internal static UserRole ParseRole(string value) => value switch
    {
        "Admin" => UserRole.Admin,
        "Customer" => UserRole.Customer,
        _ => throw new InvalidDataException("Role trong dbo.Users không hợp lệ.")
    };

    private static void ValidateUsername(string username)
    {
        ArgumentNullException.ThrowIfNull(username);
        if (string.IsNullOrWhiteSpace(username) || username.Length > 50)
            throw new ArgumentException("Username phải có từ 1 đến 50 ký tự.", nameof(username));
    }
}
