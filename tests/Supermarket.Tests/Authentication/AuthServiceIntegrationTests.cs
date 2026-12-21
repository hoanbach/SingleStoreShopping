using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Database;

namespace Supermarket.Tests.Authentication;

public sealed class AuthServiceIntegrationTests
{
    // Chỉ dành cho ba tài khoản demo của 02_SeedData.sql; không dùng làm credential ứng dụng.
    private const string SeedPassword = "Demo@123";

    [Xunit.Theory]
    [Xunit.Trait("Category", "Integration")]
    [Xunit.InlineData("admin01", UserRole.Admin)]
    [Xunit.InlineData("customer01", UserRole.Customer)]
    [Xunit.InlineData("customer02", UserRole.Customer)]
    public async Task ApprovedSeedAccountsVerifyWithIdentityV3Async(string username, UserRole role)
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        await using (var connection = await factory.OpenConnectionAsync(Xunit.TestContext.Current.CancellationToken))
        {
            Xunit.Assert.Equal(TestDatabaseGuard.ExpectedDatabase, connection.Database, ignoreCase: true);
        }

        var repository = new UserRepository(() => factory);
        var seededUser = await repository.GetByUsernameAsync(username,
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.NotNull(seededUser);
        Xunit.Assert.Equal(1, Convert.FromBase64String(seededUser.PasswordHash)[0]);
        var session = new UserSession();
        var service = new AuthService(repository, session);

        var identity = await service.LoginAsync(username, SeedPassword,
            Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.NotNull(identity);
        Xunit.Assert.Equal(username, identity.Username);
        Xunit.Assert.Equal(role, identity.Role);
        Xunit.Assert.Same(identity, session.CurrentUser);
    }
}
