using Supermarket.Core.Enums;
using Supermarket.Infrastructure.Repositories;

namespace Supermarket.Tests.Database;

public sealed class UserRepositoryIntegrationTests
{
    [Xunit.Theory]
    [Xunit.Trait("Category", "Integration")]
    [Xunit.InlineData("admin01", "Quản trị viên", UserRole.Admin)]
    [Xunit.InlineData("customer01", "Nguyễn Văn An", UserRole.Customer)]
    public async Task SeededUserMapsAllFiveApprovedColumnsAsync(string username, string fullName, UserRole role)
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using (var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken))
        {
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
        }

        var repository = new UserRepository(() => factory);
        var user = await repository.GetByUsernameAsync(username, Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.NotNull(user);
        Xunit.Assert.True(user.UserId > 0);
        Xunit.Assert.Equal(username, user.Username);
        Xunit.Assert.NotEmpty(user.PasswordHash);
        Xunit.Assert.Equal(fullName, user.FullName);
        Xunit.Assert.Equal(role, user.Role);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task UnknownUsernameReturnsNullAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var repository = new UserRepository(() => factory);
        var username = "unknown_" + Guid.NewGuid().ToString("N");

        Xunit.Assert.Null(await repository.GetByUsernameAsync(username, Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task SqlInjectionTextIsTreatedAsUsernameAsync()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var repository = new UserRepository(() => factory);

        Xunit.Assert.Null(await repository.GetByUsernameAsync("' OR 1=1 --",
            Xunit.TestContext.Current.CancellationToken));
    }
}
