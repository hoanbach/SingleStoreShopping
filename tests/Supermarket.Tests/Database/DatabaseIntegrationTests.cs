using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Tests.Database;

public sealed class DatabaseIntegrationTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public void ConnectionStringTargetsTestDatabase()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, factory.DatabaseName, ignoreCase: true);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task OpensConnectionAsync()
    {
        await using var connection = await OpenVerifiedConnectionAsync();
        Xunit.Assert.Equal(ConnectionState.Open, connection.State);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task SelectOneReturnsOneAsync()
    {
        await using var connection = await OpenVerifiedConnectionAsync();
        await using var command = new SqlCommand("SELECT 1", connection);
        Xunit.Assert.Equal(1, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task DatabaseNameIsTestDatabaseAsync()
    {
        await using var connection = await OpenVerifiedConnectionAsync();
        await using var command = new SqlCommand("SELECT DB_NAME()", connection);
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task SevenApprovedTablesExistAsync()
    {
        await using var connection = await OpenVerifiedConnectionAsync();
        await using var command = new SqlCommand("SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')", connection);
        await using var reader = await command.ExecuteReaderAsync(Xunit.TestContext.Current.CancellationToken);
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            tables.Add(reader.GetString(0));
        }

        var expected = new[] { "Users", "Categories", "Products", "Carts", "CartItems", "Orders", "OrderItems" };
        foreach (var table in expected)
        {
            Xunit.Assert.Contains(table, tables);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task VietnameseSeedCategoryCanBeReadAsync()
    {
        await using var connection = await OpenVerifiedConnectionAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.Categories WHERE Name = @name", connection);
        command.Parameters.Add("@name", SqlDbType.NVarChar, 100).Value = "Đồ uống";
        Xunit.Assert.Equal(1, await command.ExecuteScalarAsync(Xunit.TestContext.Current.CancellationToken));
    }

    private static async Task<SqlConnection> OpenVerifiedConnectionAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken);
        if (!string.Equals(connection.Database, TestDatabaseGuard.ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            await connection.DisposeAsync();
            throw new InvalidOperationException("Kết nối SQL không trỏ vào Database Test đã duyệt.");
        }

        return connection;
    }
}
