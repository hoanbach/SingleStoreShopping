using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Infrastructure.Repositories;

public sealed class CategoryRepository : ICategoryRepository
{
    private readonly Func<SqlConnectionFactory> _connectionFactory;

    public CategoryRepository(Func<SqlConnectionFactory> connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CategoryId, Name FROM dbo.Categories ORDER BY Name";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var categories = new List<Category>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            categories.Add(new Category { CategoryId = reader.GetInt32(0), Name = reader.GetString(1) });
        return categories;
    }

    public async Task<int> AddAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.Categories(Name) OUTPUT INSERTED.CategoryId VALUES(@Name)";
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default)
    {
        ValidateId(categoryId);
        ArgumentNullException.ThrowIfNull(name);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE dbo.Categories SET Name=@Name WHERE CategoryId=@CategoryId";
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default)
    {
        ValidateId(categoryId);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = await _connectionFactory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.Categories WHERE CategoryId=@CategoryId " +
                              "AND NOT EXISTS (SELECT 1 FROM dbo.Products WHERE CategoryId=@CategoryId)";
        command.Parameters.Add("@CategoryId", SqlDbType.Int).Value = categoryId;
        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
        }
        catch (SqlException error) when (error.Number == 547)
        {
            // FK vẫn bảo vệ nếu Product được thêm đồng thời sau khi kiểm tra NOT EXISTS.
            return false;
        }
    }

    private static void ValidateId(int id)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
    }
}
