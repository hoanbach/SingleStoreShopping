using System.Reflection;
using Microsoft.Data.SqlClient;
using Supermarket.Core.Enums;
using Supermarket.Core.Models;

namespace Supermarket.Tests.Database;

public sealed class DomainSchemaIntegrationTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task CostPriceCheckIsTrustedAndThereAreNoNegativeValuesAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);

        const string sql = """
            SELECT COUNT(*)
            FROM sys.check_constraints
            WHERE parent_object_id = OBJECT_ID(N'dbo.Products', N'U')
              AND name = N'CK_Products_CostPrice_NonNegative'
              AND is_disabled = 0 AND is_not_trusted = 0;
            SELECT COUNT(*) FROM dbo.Products WHERE CostPrice < 0;
            """;
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.True(await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(1, reader.GetInt32(0));
        Xunit.Assert.True(await reader.NextResultAsync(Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.True(await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, reader.GetInt32(0));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task SevenModelsMatchSqlColumnsAndNullabilityAsync()
    {
        var models = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
        {
            ["Users"] = typeof(User),
            ["Categories"] = typeof(Category),
            ["Products"] = typeof(Product),
            ["Carts"] = typeof(Cart),
            ["CartItems"] = typeof(CartItem),
            ["Orders"] = typeof(Order),
            ["OrderItems"] = typeof(OrderItem)
        };

        var expectedColumns = models.SelectMany(pair => pair.Value.GetProperties()
            .Select(property => $"{pair.Key}.{property.Name}")).OrderBy(name => name).ToArray();
        var actualColumns = new List<string>();
        var nullability = new NullabilityInfoContext();
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);

        const string sql = """
            SELECT t.name, c.name, ty.name, c.is_nullable, c.precision, c.scale, c.max_length
            FROM sys.tables AS t
            JOIN sys.columns AS c ON c.object_id = t.object_id
            JOIN sys.types AS ty ON ty.user_type_id = c.user_type_id
            WHERE t.schema_id = SCHEMA_ID(N'dbo')
              AND t.name <> N'OutboxMessages'
            """;
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Xunit.TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            var table = reader.GetString(0);
            var column = reader.GetString(1);
            var sqlType = reader.GetString(2);
            Xunit.Assert.True(models.TryGetValue(table, out var model), $"Bảng dbo.{table} không có Model.");
            var property = model!.GetProperty(column, BindingFlags.Public | BindingFlags.Instance);
            Xunit.Assert.NotNull(property);
            var expectedNullable = table == "Products" && (column is "CostPrice" or "ImageData");
            Xunit.Assert.Equal(expectedNullable, reader.GetBoolean(3));

            // Role/Status là enum trong Core nhưng lưu dưới dạng NVARCHAR trong SQL.
            var expectedType = (table, column) switch
            {
                ("Users", "Role") => typeof(UserRole),
                ("Orders", "Status") => typeof(OrderStatus),
                _ => sqlType switch
                {
                    "int" => typeof(int),
                    "nvarchar" => typeof(string),
                    "decimal" => typeof(decimal),
                    "varbinary" => typeof(byte[]),
                    "bit" => typeof(bool),
                    "datetime2" => typeof(DateTime),
                    _ => throw new Xunit.Sdk.XunitException($"Kiểu SQL chưa được duyệt: {sqlType}.")
                }
            };
            if (table == "Products" && column == "CostPrice")
            {
                expectedType = typeof(decimal?);
                Xunit.Assert.Equal((byte)18, reader.GetByte(4));
                Xunit.Assert.Equal((byte)2, reader.GetByte(5));
            }
            if (table == "Products" && column == "ImageData")
            {
                Xunit.Assert.Equal((short)-1, reader.GetInt16(6));
            }
            Xunit.Assert.Equal(expectedType, property.PropertyType);
            Xunit.Assert.Equal(expectedNullable ? NullabilityState.Nullable : NullabilityState.NotNull,
                nullability.Create(property).ReadState);
            actualColumns.Add($"{table}.{column}");
        }

        Xunit.Assert.Equal(expectedColumns, actualColumns.OrderBy(name => name).ToArray());
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task OutboxMessagesSchemaConstraintsAndIndexesMatchM11BaselineAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);

        // Kiểm tra tách biệt bảng hạ tầng dbo.OutboxMessages (không trộn vào 7 domain models).
        var expectedColumns = new Dictionary<string, (string Type, short MaxLength, byte Scale, bool Nullable, bool Identity)>(StringComparer.OrdinalIgnoreCase)
        {
            ["OutboxMessageId"] = ("bigint", 8, 0, false, true),
            ["EventId"] = ("uniqueidentifier", 16, 0, false, false),
            ["EventType"] = ("nvarchar", 200, 0, false, false),
            ["SchemaVersion"] = ("int", 4, 0, false, false),
            ["AggregateType"] = ("nvarchar", 200, 0, false, false),
            ["AggregateId"] = ("int", 4, 0, false, false),
            ["Topic"] = ("nvarchar", 500, 0, false, false),
            ["Payload"] = ("nvarchar", -1, 0, false, false),
            ["Status"] = ("nvarchar", 40, 0, false, false),
            ["OccurredAtUtc"] = ("datetime2", 7, 3, false, false),
            ["CreatedAtUtc"] = ("datetime2", 7, 3, false, false),
            ["PublishedAtUtc"] = ("datetime2", 7, 3, true, false),
            ["AttemptCount"] = ("int", 4, 0, false, false),
            ["NextAttemptAtUtc"] = ("datetime2", 7, 3, false, false),
            ["LockToken"] = ("uniqueidentifier", 16, 0, true, false),
            ["LockedUntilUtc"] = ("datetime2", 7, 3, true, false),
            ["LastError"] = ("nvarchar", 4000, 0, true, false)
        };

        const string sql = """
            SELECT c.name, ty.name, c.max_length, c.scale, c.is_nullable, c.is_identity
            FROM sys.columns AS c
            JOIN sys.types AS ty ON ty.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(N'dbo.OutboxMessages', N'U')
            ORDER BY c.column_id;

            SELECT kc.name, kc.type, i.type, i.is_disabled, i.has_filter, c.name, ic.key_ordinal, ic.is_included_column
            FROM sys.key_constraints AS kc
            JOIN sys.indexes AS i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
            JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE kc.parent_object_id = OBJECT_ID(N'dbo.OutboxMessages', N'U')
            ORDER BY kc.name, ic.key_ordinal, ic.index_column_id;

            SELECT cc.name, cc.is_disabled, cc.is_not_trusted
            FROM sys.check_constraints AS cc
            WHERE cc.parent_object_id = OBJECT_ID(N'dbo.OutboxMessages', N'U');

            SELECT i.name, i.type, i.is_disabled, i.has_filter, i.filter_definition, c.name, ic.key_ordinal, ic.is_included_column
            FROM sys.indexes AS i
            JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID(N'dbo.OutboxMessages', N'U')
              AND i.name IN (
                  N'IX_OutboxMessages_DispatchPending',
                  N'IX_OutboxMessages_DispatchExpiredLease',
                  N'IX_OutboxMessages_AggregateOrdering'
              )
            ORDER BY i.name, ic.is_included_column, ic.key_ordinal, c.name;
            """;

        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Xunit.TestContext.Current.CancellationToken);

        var actualColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            var name = reader.GetString(0);
            Xunit.Assert.True(expectedColumns.TryGetValue(name, out var expected), $"Cột dbo.OutboxMessages.{name} không nằm trong thiết kế M11.1.");
            Xunit.Assert.Equal(expected.Type, reader.GetString(1));
            Xunit.Assert.Equal(expected.MaxLength, reader.GetInt16(2));
            Xunit.Assert.Equal(expected.Scale, reader.GetByte(3));
            Xunit.Assert.Equal(expected.Nullable, reader.GetBoolean(4));
            Xunit.Assert.Equal(expected.Identity, reader.GetBoolean(5));
            actualColumns.Add(name);
        }
        Xunit.Assert.Equal(expectedColumns.Count, actualColumns.Count);

        // Kiểm tra chính xác PK_OutboxMessages và UQ_OutboxMessages_EventId (loại, index type, số cột, key_ordinal).
        Xunit.Assert.True(await reader.NextResultAsync(Xunit.TestContext.Current.CancellationToken));
        var keyRows = new List<(string Name, string KeyType, byte IndexType, bool Disabled, bool HasFilter, string Column, byte Ordinal, bool Included)>();
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            keyRows.Add((
                reader.GetString(0),
                reader.GetString(1).Trim(),
                reader.GetByte(2),
                reader.GetBoolean(3),
                reader.GetBoolean(4),
                reader.GetString(5),
                reader.GetByte(6),
                reader.GetBoolean(7)));
        }

        var pkCols = keyRows.Where(r => r.Name == "PK_OutboxMessages").ToArray();
        Xunit.Assert.Single(pkCols);
        Xunit.Assert.Equal(("PK_OutboxMessages", "PK", (byte)1, false, false, "OutboxMessageId", (byte)1, false), pkCols[0]);

        var uqCols = keyRows.Where(r => r.Name == "UQ_OutboxMessages_EventId").ToArray();
        Xunit.Assert.Single(uqCols);
        Xunit.Assert.Equal("UQ", uqCols[0].KeyType);
        Xunit.Assert.False(uqCols[0].Disabled);
        Xunit.Assert.False(uqCols[0].HasFilter);
        Xunit.Assert.Equal("EventId", uqCols[0].Column);
        Xunit.Assert.Equal((byte)1, uqCols[0].Ordinal);
        Xunit.Assert.False(uqCols[0].Included);

        Xunit.Assert.True(await reader.NextResultAsync(Xunit.TestContext.Current.CancellationToken));
        var trustedChecks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            var checkName = reader.GetString(0);
            Xunit.Assert.False(reader.GetBoolean(1), $"CHECK {checkName} đang bị disabled.");
            Xunit.Assert.False(reader.GetBoolean(2), $"CHECK {checkName} chưa trusted.");
            trustedChecks.Add(checkName);
        }
        foreach (var requiredCheck in new[]
        {
            "CK_OutboxMessages_Status",
            "CK_OutboxMessages_AttemptCount_NonNegative",
            "CK_OutboxMessages_SchemaVersion_Positive",
            "CK_OutboxMessages_AggregateId_Positive",
            "CK_OutboxMessages_EventId_NotEmpty",
            "CK_OutboxMessages_PublishedAtUtc",
            "CK_OutboxMessages_LeaseConsistency",
            "CK_OutboxMessages_Payload_IsJson"
        })
        {
            Xunit.Assert.Contains(requiredCheck, trustedChecks);
        }

        // Kiểm tra chính xác 3 nonclustered index: type, is_disabled, has_filter, filter_definition, key_ordinal và INCLUDE (không INCLUDE Payload).
        Xunit.Assert.True(await reader.NextResultAsync(Xunit.TestContext.Current.CancellationToken));
        var indexRows = new List<(string Name, byte IndexType, bool Disabled, bool HasFilter, string? Filter, string Column, byte Ordinal, bool Included)>();
        while (await reader.ReadAsync(Xunit.TestContext.Current.CancellationToken))
        {
            indexRows.Add((
                reader.GetString(0),
                reader.GetByte(1),
                reader.GetBoolean(2),
                reader.GetBoolean(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.GetByte(6),
                reader.GetBoolean(7)));
        }

        AssertIndexDefinition(
            indexRows,
            "IX_OutboxMessages_DispatchPending",
            expectedHasFilter: true,
            expectedFilterToken: "Pending",
            expectedKeys: [("NextAttemptAtUtc", 1), ("OutboxMessageId", 2)],
            expectedIncludes: ["AggregateId", "AggregateType"]);

        AssertIndexDefinition(
            indexRows,
            "IX_OutboxMessages_DispatchExpiredLease",
            expectedHasFilter: true,
            expectedFilterToken: "Processing",
            expectedKeys: [("LockedUntilUtc", 1), ("OutboxMessageId", 2)],
            expectedIncludes: ["AggregateId", "AggregateType"]);

        AssertIndexDefinition(
            indexRows,
            "IX_OutboxMessages_AggregateOrdering",
            expectedHasFilter: false,
            expectedFilterToken: null,
            expectedKeys: [("AggregateType", 1), ("AggregateId", 2), ("OutboxMessageId", 3)],
            expectedIncludes: ["Status"]);

        Xunit.Assert.DoesNotContain(indexRows, r => string.Equals(r.Column, "Payload", StringComparison.OrdinalIgnoreCase));
    }

    private static void AssertIndexDefinition(
        List<(string Name, byte IndexType, bool Disabled, bool HasFilter, string? Filter, string Column, byte Ordinal, bool Included)> allRows,
        string indexName,
        bool expectedHasFilter,
        string? expectedFilterToken,
        (string Column, byte Ordinal)[] expectedKeys,
        string[] expectedIncludes)
    {
        var rows = allRows.Where(r => r.Name == indexName).ToArray();
        Xunit.Assert.Equal(expectedKeys.Length + expectedIncludes.Length, rows.Length);
        Xunit.Assert.All(rows, r =>
        {
            Xunit.Assert.Equal((byte)2, r.IndexType); // NONCLUSTERED
            Xunit.Assert.False(r.Disabled);
            Xunit.Assert.Equal(expectedHasFilter, r.HasFilter);
            if (expectedFilterToken is not null)
            {
                Xunit.Assert.NotNull(r.Filter);
                Xunit.Assert.Contains("Status", r.Filter!, StringComparison.OrdinalIgnoreCase);
                Xunit.Assert.Contains(expectedFilterToken, r.Filter!, StringComparison.OrdinalIgnoreCase);
            }
        });

        var actualKeys = rows.Where(r => !r.Included).OrderBy(r => r.Ordinal).Select(r => (r.Column, r.Ordinal)).ToArray();
        Xunit.Assert.Equal(expectedKeys, actualKeys);

        var actualIncludes = rows.Where(r => r.Included).Select(r => r.Column).OrderBy(c => c, StringComparer.Ordinal).ToArray();
        Xunit.Assert.Equal(expectedIncludes.OrderBy(c => c, StringComparer.Ordinal).ToArray(), actualIncludes);
    }
}
