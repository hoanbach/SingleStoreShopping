using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.WPF;

namespace Supermarket.Tests.Authentication;

public sealed class AuthServiceTests
{
    private const string UnitPassword = "Unit-Test-Password-Only";

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData(UserRole.Admin)]
    [Xunit.InlineData(UserRole.Customer)]
    public async Task CorrectPasswordCreatesOnlySafeSessionIdentity(UserRole role)
    {
        var user = CreateUser(role);
        var session = new UserSession();
        var service = new AuthService(new StubRepository(user), session);

        var result = await service.LoginAsync(user.Username, UnitPassword,
            Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.NotNull(result);
        Xunit.Assert.Same(result, session.CurrentUser);
        Xunit.Assert.Equal(user.UserId, result.UserId);
        Xunit.Assert.Equal(user.Username, result.Username);
        Xunit.Assert.Equal(user.FullName, result.FullName);
        Xunit.Assert.Equal(role, result.Role);
        Xunit.Assert.DoesNotContain(typeof(SessionUser).GetProperties(),
            property => property.Name.Contains("Password", StringComparison.Ordinal));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task WrongPasswordDoesNotCreateSession()
    {
        var session = new UserSession();
        var service = new AuthService(new StubRepository(CreateUser()), session);

        Xunit.Assert.Null(await service.LoginAsync("sample01", "wrong-password",
            Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task UnknownAccountReturnsNullWithoutCreatingSession()
    {
        var session = new UserSession();
        var service = new AuthService(new StubRepository(null), session);

        Xunit.Assert.Null(await service.LoginAsync("missing01", UnitPassword,
            Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData(null, "password")]
    [Xunit.InlineData("", "password")]
    [Xunit.InlineData(" ", "password")]
    [Xunit.InlineData("sample01", null)]
    [Xunit.InlineData("sample01", "")]
    [Xunit.InlineData("sample01", " ")]
    public async Task InvalidInputIsRejectedBeforeRepositoryUse(string? username, string? password)
    {
        var repository = new StubRepository(CreateUser());
        var service = new AuthService(repository, new UserSession());

        await Xunit.Assert.ThrowsAnyAsync<ArgumentException>(() => service.LoginAsync(
            username!, password!, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.CallCount);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task UsernameBeyondSchemaLengthIsRejected()
    {
        var repository = new StubRepository(CreateUser());
        var service = new AuthService(repository, new UserSession());

        await Xunit.Assert.ThrowsAsync<ArgumentException>(() => service.LoginAsync(
            new string('u', 51), UnitPassword, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Equal(0, repository.CallCount);
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("not-base64")]
    [Xunit.InlineData("AA==")]
    [Xunit.InlineData("")]
    public async Task MalformedHashFailsWithoutCreatingSession(string hash)
    {
        var user = CreateUser();
        user.PasswordHash = hash;
        var session = new UserSession();
        var service = new AuthService(new StubRepository(user), session);

        Xunit.Assert.Null(await service.LoginAsync(user.Username, UnitPassword,
            Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task SuccessRehashNeededAuthenticatesWithoutUpdatingHash()
    {
        var user = CreateUser();
        var olderHasher = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions
        {
            IterationCount = 10_000
        }));
        user.PasswordHash = olderHasher.HashPassword(user, UnitPassword);
        var originalHash = user.PasswordHash;
        Xunit.Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded,
            new PasswordHasher<User>().VerifyHashedPassword(user, originalHash, UnitPassword));

        var session = new UserSession();
        var service = new AuthService(new StubRepository(user), session);
        var result = await service.LoginAsync(user.Username, UnitPassword,
            Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.NotNull(result);
        Xunit.Assert.Same(result, session.CurrentUser);
        Xunit.Assert.True(originalHash.AsSpan().SequenceEqual(user.PasswordHash.AsSpan()));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task InvalidRoleIsRejectedBeforeSessionCreation()
    {
        var user = CreateUser((UserRole)99);
        var session = new UserSession();
        var service = new AuthService(new StubRepository(user), session);

        await Xunit.Assert.ThrowsAsync<InvalidDataException>(() => service.LoginAsync(
            user.Username, UnitPassword, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ActiveSessionPreventsRepositoryLookupAndOverwrite()
    {
        var session = new UserSession();
        var existing = new SessionUser(4, "already", "Existing User", UserRole.Customer);
        session.SetUser(existing);
        var repository = new StubRepository(CreateUser());
        var service = new AuthService(repository, session);

        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => service.LoginAsync(
            "sample01", UnitPassword, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Same(existing, session.CurrentUser);
        Xunit.Assert.Equal(0, repository.CallCount);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task PreCanceledLoginDoesNotQueryOrCreateSession()
    {
        var repository = new StubRepository(CreateUser());
        var session = new UserSession();
        var service = new AuthService(repository, session);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.LoginAsync("sample01", UnitPassword, cancellation.Token));
        Xunit.Assert.Equal(0, repository.CallCount);
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CancellationAfterLookupDoesNotCreateSession()
    {
        var pending = new TaskCompletionSource<User?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new StubRepository(null) { Lookup = _ => pending.Task };
        var session = new UserSession();
        var service = new AuthService(repository, session);
        using var cancellation = new CancellationTokenSource();

        var login = service.LoginAsync("sample01", UnitPassword, cancellation.Token);
        Xunit.Assert.Equal(1, repository.CallCount);
        cancellation.Cancel();
        pending.SetResult(CreateUser());

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await login.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RepositoryErrorPropagatesWithoutCreatingSession()
    {
        var repository = new StubRepository(null)
        {
            Lookup = _ => Task.FromException<User?>(new InvalidOperationException("Repository unavailable."))
        };
        var session = new UserSession();
        var service = new AuthService(repository, session);

        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => service.LoginAsync(
            "sample01", UnitPassword, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void DiResolvesSingletonAuthServiceWithoutOpeningSql()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);
        services.AddSingleton<SqlConnectionFactory>(_ => throw new InvalidOperationException("SQL must stay lazy."));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var service = provider.GetRequiredService<AuthService>();
        Xunit.Assert.Same(service, provider.GetRequiredService<AuthService>());
        Xunit.Assert.Same(provider.GetRequiredService<IUserSession>(),
            provider.GetRequiredService<IUserSession>());
    }

    private static User CreateUser(UserRole role = UserRole.Admin)
    {
        var user = new User
        {
            UserId = 1,
            Username = "sample01",
            FullName = "Sample User",
            Role = role,
            PasswordHash = string.Empty
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, UnitPassword);
        return user;
    }

    private sealed class StubRepository(User? user) : IUserRepository
    {
        public Func<CancellationToken, Task<User?>>? Lookup { get; init; }
        public int CallCount { get; private set; }

        public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Lookup?.Invoke(cancellationToken) ?? Task.FromResult(user);
        }
    }
}
