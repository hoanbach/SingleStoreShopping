using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;

namespace Supermarket.Tests.Session;

public sealed class UserSessionTests
{
    private static SessionUser Admin => new(1, "admin01", "Quản trị", UserRole.Admin);

    [Xunit.Fact]
    public void NewSessionIsEmptyAndClearIsIdempotent()
    {
        IUserSession session = new UserSession();

        Xunit.Assert.Null(session.CurrentUser);
        session.Clear();
        session.Clear();
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    public void SetUserKeepsOnlySafeImmutableIdentity()
    {
        IUserSession session = new UserSession();
        var user = Admin;

        session.SetUser(user);

        Xunit.Assert.Same(user, session.CurrentUser);
        Xunit.Assert.Equal(UserRole.Admin, session.CurrentUser!.Role);
        Xunit.Assert.DoesNotContain(typeof(SessionUser).GetProperties(), p => p.Name.Contains("Password", StringComparison.OrdinalIgnoreCase));
        Xunit.Assert.All(typeof(SessionUser).GetProperties(), p => Xunit.Assert.False(p.CanWrite));
    }

    [Xunit.Theory]
    [Xunit.InlineData(0, "admin01", UserRole.Admin)]
    [Xunit.InlineData(-1, "admin01", UserRole.Admin)]
    [Xunit.InlineData(1, "", UserRole.Admin)]
    [Xunit.InlineData(1, "  ", UserRole.Admin)]
    [Xunit.InlineData(1, "admin01", (UserRole)0)]
    [Xunit.InlineData(1, "admin01", (UserRole)99)]
    public void SetUserRejectsInvalidIdentity(int id, string username, UserRole role)
    {
        IUserSession session = new UserSession();

        Xunit.Assert.ThrowsAny<ArgumentException>(() => session.SetUser(new SessionUser(id, username, "Tên", role)));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    public void SetUserRejectsNull()
    {
        IUserSession session = new UserSession();

        Xunit.Assert.Throws<ArgumentNullException>(() => session.SetUser(null!));
        Xunit.Assert.Null(session.CurrentUser);
    }

    [Xunit.Fact]
    public void ActiveSessionCannotBeOverwrittenButCanSwitchAfterLogout()
    {
        IUserSession session = new UserSession();
        var customer = new SessionUser(2, "customer01", "Khách hàng", UserRole.Customer);
        session.SetUser(Admin);

        Xunit.Assert.Throws<InvalidOperationException>(() => session.SetUser(customer));
        Xunit.Assert.Equal(1, session.CurrentUser!.UserId);

        session.Clear();
        session.SetUser(customer);
        Xunit.Assert.Same(customer, session.CurrentUser);
    }

    [Xunit.Fact]
    public void DiRegistrationProvidesOneSessionInstance()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IUserSession, UserSession>();
        using var provider = services.BuildServiceProvider();

        var first = provider.GetRequiredService<IUserSession>();
        var second = provider.GetRequiredService<IUserSession>();

        Xunit.Assert.Same(first, second);
        first.SetUser(Admin);
        Xunit.Assert.Equal(1, second.CurrentUser!.UserId);
    }
}
