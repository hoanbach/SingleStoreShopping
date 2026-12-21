using Supermarket.Infrastructure.Data;

namespace Supermarket.Tests.Database;

public sealed class SqlConnectionFactoryTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void MissingConnectionStringIsRejected()
    {
        Xunit.Assert.Throws<ArgumentException>(() => new SqlConnectionFactory(string.Empty));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void MissingEnvironmentVariableIsRejected()
    {
        var unknownVariable = "SUPERMARKET_MISSING_" + Guid.NewGuid().ToString("N");
        Xunit.Assert.Throws<InvalidOperationException>(() => SqlConnectionFactory.FromEnvironment(unknownVariable));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void InvalidConnectionStringIsRejectedWithoutConnecting()
    {
        Xunit.Assert.Throws<ArgumentException>(() => new SqlConnectionFactory("invalid-keyword=value"));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void MainDatabaseIsRejectedBeforeOpeningConnection()
    {
        const string mainConnection = "Server=localhost;Database=SingleStoreSupermarket;Integrated Security=True";
        Xunit.Assert.Throws<InvalidOperationException>(() => TestDatabaseGuard.CreateFactory(mainConnection));
    }
}
