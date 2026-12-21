using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Infrastructure.Data;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.ViewModels.Login;

namespace Supermarket.Tests.Login;

public sealed class LoginViewModelTests
{
    private const string TestPassword = "VM-test-password";

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task UsernameValidationPropertyChangedAndPasswordParameter()
    {
        using var context = new LoginContext();
        var login = context.Login;
        var changed = new List<string?>();
        login.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Xunit.Assert.False(login.LoginCommand.CanExecute(null));
        login.Username = "admin01";
        Xunit.Assert.True(login.LoginCommand.CanExecute(null));
        Xunit.Assert.Contains(nameof(LoginViewModel.Username), changed);
        await login.LoginCommand.ExecuteAsync(null);
        Xunit.Assert.Equal("Vui lòng nhập mật khẩu.", login.ErrorMessage);
        Xunit.Assert.Contains(nameof(LoginViewModel.ErrorMessage), changed);
        login.Username = new string('x', 51);
        Xunit.Assert.False(login.LoginCommand.CanExecute(TestPassword));
        Xunit.Assert.Equal("Tên đăng nhập phải có từ 1 đến 50 ký tự.", login.ErrorMessage);
        Xunit.Assert.DoesNotContain(typeof(LoginViewModel).GetProperties(),
            property => property.Name.Contains("Password", StringComparison.Ordinal));
        Xunit.Assert.Equal(0, context.Users.CallCount);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task WrongPasswordAndUnknownUserShowSameSafeError()
    {
        using var context = new LoginContext();
        context.Users.Users.Add("admin01", CreateUser("admin01", UserRole.Admin));
        context.Login.Username = "admin01";
        await context.Login.LoginCommand.ExecuteAsync("wrong");
        var error = context.Login.ErrorMessage;
        Xunit.Assert.Equal("Tên đăng nhập hoặc mật khẩu không đúng.", error);
        Xunit.Assert.Null(context.Session.CurrentUser);
        context.Login.Username = "unknown";
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.Equal(error, context.Login.ErrorMessage);
        Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task AdminLogoutResetsLoginAndNextCustomerGetsNewShell()
    {
        using var context = new LoginContext();
        context.Users.Users.Add("admin01", CreateUser("admin01", UserRole.Admin));
        context.Users.Users.Add("customer01", CreateUser("customer01", UserRole.Customer));
        context.Login.Username = "admin01";
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        var adminShell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
        Xunit.Assert.Equal(PageRoute.AdminDashboard, context.Navigation.CurrentPage);
        Xunit.Assert.Equal(UserRole.Admin, context.Session.CurrentUser!.Role);

        adminShell.LogoutCommand.Execute(null);
        Xunit.Assert.Null(context.Session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
        Xunit.Assert.Null(context.Main.CurrentViewModel);
        Xunit.Assert.Equal(string.Empty, context.Login.Username);
        Xunit.Assert.Null(context.Login.ErrorMessage);
        Xunit.Assert.False(adminShell.LogoutCommand.CanExecute(null));

        context.Login.Username = "customer01";
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.IsType<CustomerShellViewModel>(context.Main.CurrentViewModel);
        Xunit.Assert.Equal(PageRoute.CustomerShopping, context.Navigation.CurrentPage);
        Xunit.Assert.Equal(UserRole.Customer, context.Session.CurrentUser!.Role);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task BusyCommandRejectsConcurrentExecution()
    {
        using var context = new LoginContext();
        var pending = new TaskCompletionSource<User?>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Users.Lookup = (_, _) => pending.Task;
        context.Login.Username = "admin01";
        var changed = new List<string?>();
        context.Login.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var first = context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.True(context.Login.IsBusy);
        Xunit.Assert.False(context.Login.LoginCommand.CanExecute(TestPassword));
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.Equal(1, context.Users.CallCount);
        pending.SetResult(null);
        await first;
        Xunit.Assert.False(context.Login.IsBusy);
        Xunit.Assert.Contains(nameof(LoginViewModel.IsBusy), changed);
        Xunit.Assert.True(context.Login.LoginCommand.CanExecute(TestPassword));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task CancellationPreventsSessionAndStaleResult()
    {
        using var context = new LoginContext();
        var pending = new TaskCompletionSource<User?>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Users.Lookup = (_, _) => pending.Task;
        context.Login.Username = "admin01";
        var command = context.Login.LoginCommand.ExecuteAsync(TestPassword);
        context.Login.ResetForLogin();
        pending.SetResult(CreateUser("admin01", UserRole.Admin));
        await command;
        Xunit.Assert.Null(context.Session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
        Xunit.Assert.Equal(string.Empty, context.Login.Username);
        Xunit.Assert.Null(context.Login.ErrorMessage);
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData(true)]
    [Xunit.InlineData(false)]
    public async Task SqlAndConfigurationErrorsAreSafeAndDistinctFromBadCredentials(bool sqlError)
    {
        using var context = new LoginContext();
        context.Users.Lookup = (_, _) => sqlError
            ? Task.FromException<User?>(new FakeDbException())
            : Task.FromException<User?>(new InvalidOperationException("Connection detail must stay hidden."));
        context.Login.Username = "admin01";
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.NotNull(context.Login.ErrorMessage);
        Xunit.Assert.NotEqual("Tên đăng nhập hoặc mật khẩu không đúng.", context.Login.ErrorMessage);
        Xunit.Assert.DoesNotContain("Connection detail", context.Login.ErrorMessage);
        Xunit.Assert.Null(context.Session.CurrentUser);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task InvalidRoleDataDoesNotLeakExceptionOrCreateSession()
    {
        using var context = new LoginContext();
        context.Users.Lookup = (_, _) => Task.FromResult<User?>(CreateUser("admin01", (UserRole)99));
        context.Login.Username = "admin01";

        await context.Login.LoginCommand.ExecuteAsync(TestPassword);

        Xunit.Assert.Equal("Dữ liệu tài khoản không hợp lệ. Vui lòng liên hệ quản trị viên.",
            context.Login.ErrorMessage);
        Xunit.Assert.Null(context.Session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task FailedShellCreationClearsSessionAndDisposesScope()
    {
        var probe = new DisposeProbe();
        using var context = new LoginContext(services =>
        {
            services.AddScoped(_ => probe);
            services.AddScoped<AdminShellViewModel>(provider =>
            {
                _ = provider.GetRequiredService<DisposeProbe>();
                throw new InvalidOperationException("Shell initialization failure.");
            });
        });
        context.Users.Users.Add("admin01", CreateUser("admin01", UserRole.Admin));
        context.Login.Username = "admin01";
        await context.Login.LoginCommand.ExecuteAsync(TestPassword);
        Xunit.Assert.True(probe.Disposed);
        Xunit.Assert.Null(context.Session.CurrentUser);
        Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
        Xunit.Assert.Null(context.Main.CurrentViewModel);
        Xunit.Assert.Equal("Không thể mở giao diện. Vui lòng thử lại.", context.Login.ErrorMessage);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void MainAndLoginResolveWithoutSqlConfiguration()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);
        services.AddSingleton<SqlConnectionFactory>(_ => throw new InvalidOperationException("SQL is unavailable."));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        var main = provider.GetRequiredService<MainViewModel>();
        Xunit.Assert.Same(main, provider.GetRequiredService<MainViewModel>());
        Xunit.Assert.Same(main.Login, provider.GetRequiredService<LoginViewModel>());
        Xunit.Assert.Null(main.CurrentViewModel);
    }

    private static User CreateUser(string username, UserRole role)
    {
        var user = new User
        {
            UserId = role == UserRole.Admin ? 1 : 2,
            Username = username,
            FullName = username,
            Role = role,
            PasswordHash = string.Empty
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, TestPassword);
        return user;
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public Dictionary<string, User> Users { get; } = new();
        public Func<string, CancellationToken, Task<User?>>? Lookup { get; set; }
        public int CallCount { get; private set; }

        public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
        {
            CallCount++;
            if (Lookup is not null) return Lookup(username, cancellationToken);
            Users.TryGetValue(username, out var user);
            return Task.FromResult(user);
        }
    }

    private sealed class LoginContext : IDisposable
    {
        private readonly ServiceProvider _provider;
        public FakeUserRepository Users { get; } = new();
        public IUserSession Session { get; }
        public INavigationService Navigation { get; }
        public MainViewModel Main { get; }
        public LoginViewModel Login => Main.Login;

        public LoginContext(Action<ServiceCollection>? configure = null)
        {
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            services.AddSingleton<IUserRepository>(Users);
            configure?.Invoke(services);
            _provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            Session = _provider.GetRequiredService<IUserSession>();
            Navigation = _provider.GetRequiredService<INavigationService>();
            Main = _provider.GetRequiredService<MainViewModel>();
        }

        public void Dispose() => _provider.Dispose();
    }

    private sealed class FakeDbException() : DbException("SQL detail must stay hidden.");
    private sealed class DisposeProbe : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
