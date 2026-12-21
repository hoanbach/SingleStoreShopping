using Supermarket.Infrastructure.Data;

namespace Supermarket.Tests.Database;

internal static class TestDatabaseGuard
{
    internal const string ExpectedDatabase = "SingleStoreSupermarket_Test";
    internal const string EnvironmentVariable = "SUPERMARKET_TEST_DB_CONNECTION_STRING";
    internal const string LocalSettingsFile = "database-test.local.txt";

    internal static SqlConnectionFactory CreateFactory(string connectionString)
    {
        var factory = new SqlConnectionFactory(connectionString);
        if (!string.Equals(factory.DatabaseName, ExpectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            // Kiểm tra trước khi mở kết nối để test không bao giờ chạy SELECT nhầm DB chính.
            throw new InvalidOperationException($"Integration test chỉ được dùng database {ExpectedDatabase}.");
        }

        return factory;
    }

    internal static SqlConnectionFactory FromConfigurationOrSkip()
    {
        var value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(value))
        {
            var localPath = Path.Combine(AppContext.BaseDirectory, LocalSettingsFile);
            if (File.Exists(localPath))
            {
                value = File.ReadAllText(localPath).Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            Xunit.Assert.Skip($"Thiếu {EnvironmentVariable} hoặc {LocalSettingsFile}; Integration Test chưa chạy.");
        }

        return CreateFactory(value!);
    }
}
