using System.Data;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Infrastructure.Repositories;

namespace Supermarket.Tests.Catalog;

public sealed class ProductRepositoryQueryTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ListQueryUsesTypedParametersAndOnlyImagePresence()
    {
        using var connection = new SqlConnection();
        using var command = ProductRepository.CreateListCommand(connection, "  %_\u005b\\  ", 3,
            ProductStockFilter.LowStock);

        Xunit.Assert.Contains("CASE WHEN p.ImageData IS NULL", command.CommandText);
        Xunit.Assert.DoesNotContain("p.ImageData,", command.CommandText);
        Xunit.Assert.Contains("p.Name LIKE N'%' + @Search + N'%'", command.CommandText);
        Xunit.Assert.Equal(SqlDbType.NVarChar, command.Parameters["@Search"].SqlDbType);
        Xunit.Assert.Equal(300, command.Parameters["@Search"].Size);
        Xunit.Assert.Equal("\\%\\_\\[\\\\", command.Parameters["@Search"].Value);
        Xunit.Assert.Equal(SqlDbType.Int, command.Parameters["@CategoryId"].SqlDbType);
        Xunit.Assert.Equal(3, command.Parameters["@CategoryId"].Value);
        Xunit.Assert.Equal((int)ProductStockFilter.LowStock, command.Parameters["@StockFilter"].Value);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void EmptyOptionalFiltersUseSqlNull()
    {
        using var connection = new SqlConnection();
        using var command = ProductRepository.CreateListCommand(connection, " ", null, ProductStockFilter.All);

        Xunit.Assert.Equal(DBNull.Value, command.Parameters["@Search"].Value);
        Xunit.Assert.Equal(DBNull.Value, command.Parameters["@CategoryId"].Value);
    }
}
