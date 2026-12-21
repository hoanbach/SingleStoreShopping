using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;

namespace Supermarket.Tests.Navigation;

public sealed class NavigationServiceTests
{
    private static SessionUser Admin => new(1, "admin01", "Admin", UserRole.Admin);
    private static SessionUser Customer => new(2, "customer01", "Customer", UserRole.Customer);

    [Xunit.Fact]
    public void StartsAtLoginAndRequiresSession()
    {
        var navigation = new NavigationService(new UserSession());
        Xunit.Assert.Equal(AppRegion.Login, navigation.CurrentRegion);
        Xunit.Assert.Null(navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        Xunit.Assert.False(navigation.CanGoBack);

        Xunit.Assert.Throws<InvalidOperationException>(navigation.EnterSession);
        Xunit.Assert.Throws<InvalidOperationException>(() => navigation.NavigateTo(PageRoute.AdminDashboard));
        Xunit.Assert.Throws<InvalidOperationException>(navigation.GoBack);
        Xunit.Assert.Equal(AppRegion.Login, navigation.CurrentRegion);
    }

    [Xunit.Theory]
    [Xunit.InlineData(UserRole.Admin, AppRegion.AdminShell, PageRoute.AdminDashboard)]
    [Xunit.InlineData(UserRole.Customer, AppRegion.CustomerShell, PageRoute.CustomerShopping)]
    public void EnterSessionChoosesRoleHome(UserRole role, AppRegion expectedRegion, PageRoute expectedPage)
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(1, "user", "User", role));
        var navigation = new NavigationService(session);

        navigation.EnterSession();

        Xunit.Assert.Equal(expectedRegion, navigation.CurrentRegion);
        Xunit.Assert.Equal(expectedPage, navigation.CurrentPage);
        Xunit.Assert.Throws<InvalidOperationException>(navigation.EnterSession);
    }

    [Xunit.Fact]
    public void AdminCannotNavigateToCustomerPageAndViceVersa()
    {
        var admin = CreateNavigation(Admin);
        var customer = CreateNavigation(Customer);

        Xunit.Assert.Throws<InvalidOperationException>(() => admin.NavigateTo(PageRoute.CustomerCart));
        Xunit.Assert.Throws<InvalidOperationException>(() => customer.NavigateTo(PageRoute.AdminOrders));
        Xunit.Assert.Equal(PageRoute.AdminDashboard, admin.CurrentPage);
        Xunit.Assert.Equal(PageRoute.CustomerShopping, customer.CurrentPage);
    }

    [Xunit.Fact]
    public void InvalidRouteOrOrderIdLeavesStateAndEventsUnchanged()
    {
        var navigation = CreateNavigation(Admin);
        var changes = new List<string?>();
        navigation.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        Xunit.Assert.Throws<InvalidOperationException>(() => navigation.NavigateTo((PageRoute)999));
        Xunit.Assert.Throws<ArgumentException>(() => navigation.NavigateTo(PageRoute.AdminOrderDetail));
        Xunit.Assert.Throws<ArgumentException>(() => navigation.NavigateTo(PageRoute.AdminOrderDetail, 0));
        Xunit.Assert.Throws<ArgumentException>(() => navigation.NavigateTo(PageRoute.AdminProducts, 5));

        Xunit.Assert.Equal(PageRoute.AdminDashboard, navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        Xunit.Assert.Empty(changes);
    }

    [Xunit.Fact]
    public void DetailAndBackNotifyAndClearOrderId()
    {
        var navigation = CreateNavigation(Admin);
        var changes = new List<string?>();
        navigation.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        navigation.NavigateTo(PageRoute.AdminOrders);
        navigation.NavigateTo(PageRoute.AdminOrderDetail, 42);
        Xunit.Assert.True(navigation.CanGoBack);
        Xunit.Assert.Equal(42, navigation.CurrentOrderId);

        navigation.GoBack();
        Xunit.Assert.Equal(PageRoute.AdminOrders, navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        Xunit.Assert.False(navigation.CanGoBack);
        Xunit.Assert.Contains(nameof(INavigationService.CurrentPage), changes);
        Xunit.Assert.Contains(nameof(INavigationService.CurrentOrderId), changes);
        Xunit.Assert.Contains(nameof(INavigationService.CanGoBack), changes);
        Xunit.Assert.Throws<InvalidOperationException>(navigation.GoBack);
    }

    [Xunit.Fact]
    public void CustomerDetailReturnsToHistory()
    {
        var navigation = CreateNavigation(Customer);
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 17);
        navigation.GoBack();

        Xunit.Assert.Equal(PageRoute.CustomerHistory, navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
    }

    [Xunit.Fact]
    public void ResetOnlyClearsNavigationAndAllowsDifferentAccountAfterLogout()
    {
        var session = new UserSession();
        var admin = Admin;
        session.SetUser(admin);
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.AdminOrderDetail, 9);
        var changes = new List<string?>();
        navigation.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        navigation.ResetToLogin();
        navigation.ResetToLogin();
        Xunit.Assert.Same(admin, session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, navigation.CurrentRegion);
        Xunit.Assert.Null(navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
        Xunit.Assert.False(navigation.CanGoBack);
        Xunit.Assert.Contains(nameof(INavigationService.CurrentRegion), changes);

        session.Clear();
        session.SetUser(Customer);
        navigation.EnterSession();
        Xunit.Assert.Equal(AppRegion.CustomerShell, navigation.CurrentRegion);
        Xunit.Assert.Equal(PageRoute.CustomerShopping, navigation.CurrentPage);
    }

    [Xunit.Fact]
    public void StaleSessionCannotNavigateUntilReset()
    {
        var session = new UserSession();
        session.SetUser(Admin);
        var navigation = new NavigationService(session);
        navigation.EnterSession();

        session.Clear();
        var customer = Customer;
        session.SetUser(customer);
        Xunit.Assert.Throws<InvalidOperationException>(() => navigation.NavigateTo(PageRoute.AdminProducts));
        Xunit.Assert.Equal(PageRoute.AdminDashboard, navigation.CurrentPage);

        navigation.ResetToLogin();
        Xunit.Assert.Same(customer, session.CurrentUser);
    }

    [Xunit.Fact]
    public void LogoutClearsSessionBeforeNavigationReset()
    {
        var session = new UserSession();
        session.SetUser(Admin);
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.AdminOrderDetail, 9);

        session.Clear();
        Xunit.Assert.Throws<InvalidOperationException>(() => navigation.NavigateTo(PageRoute.AdminOrders));
        navigation.ResetToLogin();

        Xunit.Assert.Null(session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, navigation.CurrentRegion);
        Xunit.Assert.Null(navigation.CurrentPage);
        Xunit.Assert.Null(navigation.CurrentOrderId);
    }

    [Xunit.Fact]
    public void InvalidRoleInSessionCannotEnter()
    {
        var session = new MutableSession { CurrentUser = new SessionUser(1, "user", "User", (UserRole)99) };
        var navigation = new NavigationService(session);
        Xunit.Assert.Throws<InvalidOperationException>(navigation.EnterSession);
        Xunit.Assert.Equal(AppRegion.Login, navigation.CurrentRegion);
    }

    [Xunit.Fact]
    public void DiProvidesOneNavigationAndSessionInstance()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IUserSession, UserSession>();
        services.AddSingleton<INavigationService, NavigationService>();
        using var provider = services.BuildServiceProvider();

        var first = provider.GetRequiredService<INavigationService>();
        var second = provider.GetRequiredService<INavigationService>();
        Xunit.Assert.Same(first, second);
        provider.GetRequiredService<IUserSession>().SetUser(Admin);
        first.EnterSession();
        Xunit.Assert.Equal(AppRegion.AdminShell, second.CurrentRegion);
    }

    private static NavigationService CreateNavigation(SessionUser user)
    {
        var session = new UserSession();
        session.SetUser(user);
        var navigation = new NavigationService(session);
        navigation.EnterSession();
        return navigation;
    }

    private sealed class MutableSession : IUserSession
    {
        public SessionUser? CurrentUser { get; set; }
        public void SetUser(SessionUser user) => CurrentUser = user;
        public void Clear() => CurrentUser = null;
    }
}
