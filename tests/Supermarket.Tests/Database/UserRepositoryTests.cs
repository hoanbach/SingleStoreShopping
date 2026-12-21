using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Repositories;
using Supermarket.WPF;

namespace Supermarket.Tests.Database;

public sealed class UserRepositoryTests
{
    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("Admin", UserRole.Admin)]
    [Xunit.InlineData("Customer", UserRole.Customer)]
    public void ApprovedSqlRolesMapExactly(string sqlRole, UserRole expected)
    {
        Xunit.Assert.Equal(expected, UserRepository.ParseRole(sqlRole));
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData("Guest")]
    [Xunit.InlineData("admin")]
    [Xunit.InlineData("")]
    public void UnknownSqlRoleIsRejected(string sqlRole)
    {
        Xunit.Assert.Throws<InvalidDataException>(() => UserRepository.ParseRole(sqlRole));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void LookupUsesNVarCharParameterWithoutEmbeddingInputInSql()
    {
        const string attemptedInjection = "' OR 1=1 --";
        using var connection = new SqlConnection();
        using var command = UserRepository.CreateLookupCommand(connection, attemptedInjection);

        Xunit.Assert.Contains("FROM dbo.Users WHERE Username = @Username", command.CommandText);
        Xunit.Assert.DoesNotContain(attemptedInjection, command.CommandText);
        var parameter = Xunit.Assert.Single(command.Parameters.Cast<SqlParameter>());
        Xunit.Assert.Equal("@Username", parameter.ParameterName);
        Xunit.Assert.Equal(SqlDbType.NVarChar, parameter.SqlDbType);
        Xunit.Assert.Equal(50, parameter.Size);
        Xunit.Assert.Equal(attemptedInjection, parameter.Value);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task InvalidUsernameIsRejectedBeforeResolvingConnection()
    {
        var repository = new UserRepository(() => throw new InvalidOperationException("Factory should not run."));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetByUsernameAsync(" ", Xunit.TestContext.Current.CancellationToken));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetByUsernameAsync(new string('a', 51), Xunit.TestContext.Current.CancellationToken));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CancellationIsObservedBeforeResolvingConnection()
    {
        var repository = new UserRepository(() => throw new InvalidOperationException("Factory should not run."));
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repository.GetByUsernameAsync("admin01", source.Token));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task DiRegistrationResolvesWithoutSqlConfigurationAndPropagatesFailureOnUse()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);
        services.AddSingleton<SqlConnectionFactory>(_ => throw new InvalidOperationException("Thiếu cấu hình thử nghiệm."));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var repository = provider.GetRequiredService<IUserRepository>();
        Xunit.Assert.IsType<UserRepository>(repository);
        Xunit.Assert.Same(repository, provider.GetRequiredService<IUserRepository>());
        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.GetByUsernameAsync("admin01", Xunit.TestContext.Current.CancellationToken));
    }
}
