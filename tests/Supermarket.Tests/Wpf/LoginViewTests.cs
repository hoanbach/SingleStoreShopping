using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using CommunityToolkit.Mvvm.Input;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.ViewModels.Login;
using Supermarket.WPF.Views.Login;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class LoginViewTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ApprovedLogoAndHeroImageLoadFromPackResources()
    {
        WpfTestHost.Run(() =>
        {
            var view = new LoginView();
            var logo = Xunit.Assert.IsType<BitmapImage>(view.Resources["LoginLogoImage"]);
            var hero = Xunit.Assert.IsType<BitmapImage>(view.Resources["LoginHeroImage"]);
            Xunit.Assert.True(logo.PixelWidth > 0 && logo.PixelHeight > 0);
            Xunit.Assert.True(hero.PixelWidth > 0 && hero.PixelHeight > 0);
            Xunit.Assert.Same(logo, Xunit.Assert.IsType<Image>(view.FindName("LoginLogo")).Source);
            var heroLogo = Xunit.Assert.IsType<Image>(view.FindName("HeroLogo"));
            Xunit.Assert.Same(logo, heroLogo.Source);
            Xunit.Assert.IsType<StackPanel>(heroLogo.Parent);
            Xunit.Assert.EndsWith("/Assets/Login/logo-isolated.png",
                logo.UriSource.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Xunit.Assert.StartsWith("pack://application:,,,/Supermarket.WPF;component/Assets/Login/",
                hero.UriSource.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Xunit.Assert.Equal(new CornerRadius(32),
                Xunit.Assert.IsType<Border>(view.FindName("LoginPanel")).CornerRadius);
            Xunit.Assert.IsType<Grid>(view.FindName("UsernameIcon"));
            Xunit.Assert.IsType<Grid>(view.FindName("PasswordIcon"));
        });
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void LoginPanelMatchesHeroHeightWithoutScrolling()
    {
        WpfTestHost.Run(() =>
        {
            var view = new LoginView();
            view.Measure(new Size(1280, 720));
            view.Arrange(new Rect(0, 0, 1280, 720));

            var hero = Xunit.Assert.IsType<Grid>(view.FindName("HeroPanel"));
            var panel = Xunit.Assert.IsType<Border>(view.FindName("LoginPanel"));
            Xunit.Assert.Equal(hero.ActualHeight, panel.ActualHeight);
            Xunit.Assert.Equal(720, panel.ActualHeight);
            Xunit.Assert.IsType<Viewbox>(panel.Child);
        });
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void PasswordVisibilityKeepsExactInputOnlyInActiveControl()
    {
        WpfTestHost.Run(() =>
        {
            var view = new LoginView();
            var hidden = Xunit.Assert.IsType<PasswordBox>(view.FindName("HiddenPassword"));
            var visible = Xunit.Assert.IsType<TextBox>(view.FindName("VisiblePassword"));
            var toggle = Xunit.Assert.IsType<ToggleButton>(view.FindName("ShowPasswordToggle"));
            var eyeSlash = Xunit.Assert.IsType<Line>(view.FindName("EyeSlash"));
            Xunit.Assert.IsType<Grid>(toggle.Content);
            Xunit.Assert.Equal(Visibility.Collapsed, eyeSlash.Visibility);
            hidden.Password = "  mật khẩu thử  ";

            toggle.IsChecked = true;
            Xunit.Assert.Equal("  mật khẩu thử  ", visible.Text);
            Xunit.Assert.Empty(hidden.Password);
            Xunit.Assert.Equal(Visibility.Collapsed, hidden.Visibility);
            Xunit.Assert.Equal(Visibility.Visible, eyeSlash.Visibility);
            Xunit.Assert.Equal("Ẩn mật khẩu", AutomationProperties.GetName(toggle));

            toggle.IsChecked = false;
            Xunit.Assert.Equal("  mật khẩu thử  ", hidden.Password);
            Xunit.Assert.Empty(visible.Text);
            Xunit.Assert.Equal(Visibility.Collapsed, visible.Visibility);
            Xunit.Assert.Equal(Visibility.Collapsed, eyeSlash.Visibility);
            Xunit.Assert.Equal("Hiện mật khẩu", AutomationProperties.GetName(toggle));
        });
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task SubmitPassesPasswordOnlyDuringCommandInvocation()
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Window? window = null;
        LoginSubmitButton? button = null;
        PasswordBox? hidden = null;
        WpfTestHost.Run(() =>
        {
            var view = new LoginView();
            button = Xunit.Assert.IsType<LoginSubmitButton>(view.FindName("LoginButton"));
            hidden = Xunit.Assert.IsType<PasswordBox>(view.FindName("HiddenPassword"));
            hidden.Password = "  keep spaces  ";
            button.Command = new RelayCommand<string?>(value => completion.TrySetResult(value));
            window = new Window { Content = view };
            window.Show();

            var peer = new ButtonAutomationPeer(button);
            var invoke = Xunit.Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));
            invoke.Invoke();
        });
        try
        {
            Xunit.Assert.Equal("  keep spaces  ",
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(5),
                    Xunit.TestContext.Current.CancellationToken));
            WpfTestHost.Run(() =>
            {
                Xunit.Assert.Null(button!.CommandParameter);
                Xunit.Assert.Empty(hidden!.Password);
            });
        }
        finally
        {
            WpfTestHost.Run(() => window?.Close());
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task SubmitButtonDisablesWhileAuthenticationIsPending()
    {
        var pending = new TaskCompletionSource<User?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new PendingUserRepository(pending.Task);
        ServiceProvider? provider = null;
        MainWindow? window = null;
        Window? previousWindow = null;
        Task? firstAttempt = null;
        LoginSubmitButton? button = null;

        try
        {
            WpfTestHost.Run(() =>
            {
                var services = new ServiceCollection();
                App.ConfigureServices(services);
                services.AddSingleton<IUserRepository>(repository);
                provider = services.BuildServiceProvider(new ServiceProviderOptions
                {
                    ValidateScopes = true,
                    ValidateOnBuild = true
                });
                previousWindow = Application.Current.MainWindow;
                window = provider.GetRequiredService<MainWindow>();
                Application.Current.MainWindow = window;
                window.Show();
                window.UpdateLayout();

                var view = Xunit.Assert.IsType<LoginView>(FindDescendant<LoginView>(window));
                Xunit.Assert.IsType<TextBox>(view.FindName("UsernameInput")).Text = "admin01";
                Xunit.Assert.IsType<PasswordBox>(view.FindName("HiddenPassword")).Password = "temporary-password";
                button = Xunit.Assert.IsType<LoginSubmitButton>(view.FindName("LoginButton"));
                var peer = new ButtonAutomationPeer(button);
                Xunit.Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
            });

            await repository.Entered.WaitAsync(TimeSpan.FromSeconds(5),
                Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                var login = provider!.GetRequiredService<LoginViewModel>();
                Xunit.Assert.True(login.IsBusy);
                Xunit.Assert.False(button!.IsEnabled);
                firstAttempt = login.LoginCommand.ExecutionTask;
                Xunit.Assert.NotNull(firstAttempt);
                _ = login.LoginCommand.ExecuteAsync("another-attempt");
                Xunit.Assert.Equal(1, repository.CallCount);
            });

            pending.SetResult(null);
            await firstAttempt!.WaitAsync(TimeSpan.FromSeconds(5),
                Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                Xunit.Assert.False(provider!.GetRequiredService<LoginViewModel>().IsBusy);
                Xunit.Assert.Equal(1, repository.CallCount);
            });
        }
        finally
        {
            pending.TrySetResult(null);
            WpfTestHost.Run(() =>
            {
                window?.Close();
                Application.Current.MainWindow = previousWindow;
                provider?.Dispose();
            });
        }
    }

    [Xunit.Theory]
    [Xunit.Trait("Category", "Unit")]
    [Xunit.InlineData(UserRole.Admin, AppRegion.AdminShell)]
    [Xunit.InlineData(UserRole.Customer, AppRegion.CustomerShell)]
    public async Task ActualLoginButtonOpensShellForAuthenticatedRole(UserRole role, AppRegion expectedRegion)
    {
        var entered = new TaskCompletionSource<AppRegion>(TaskCreationOptions.RunContinuationsAsynchronously);
        ServiceProvider? provider = null;
        MainWindow? window = null;
        Window? previousWindow = null;
        LoginSubmitButton? button = null;
        PasswordBox? passwordBox = null;

        try
        {
            WpfTestHost.Run(() =>
            {
                var user = new User
                {
                    UserId = role == UserRole.Admin ? 1 : 2,
                    Username = role == UserRole.Admin ? "admin01" : "customer01",
                    FullName = "Tài khoản kiểm thử UI",
                    Role = role,
                    PasswordHash = string.Empty
                };
                user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "UI-test-password");
                var services = new ServiceCollection();
                App.ConfigureServices(services);
                services.AddSingleton<IUserRepository>(new TestUserRepository(user));
                provider = services.BuildServiceProvider(new ServiceProviderOptions
                {
                    ValidateScopes = true,
                    ValidateOnBuild = true
                });
                previousWindow = Application.Current.MainWindow;
                window = provider.GetRequiredService<MainWindow>();
                var navigation = provider.GetRequiredService<INavigationService>();
                navigation.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(INavigationService.CurrentRegion) &&
                        navigation.CurrentRegion != AppRegion.Login)
                        entered.TrySetResult(navigation.CurrentRegion);
                };
                Application.Current.MainWindow = window;
                window.Show();
                window.UpdateLayout();

                var view = Xunit.Assert.IsType<LoginView>(FindDescendant<LoginView>(window));
                Xunit.Assert.IsType<TextBox>(view.FindName("UsernameInput")).Text = user.Username;
                passwordBox = Xunit.Assert.IsType<PasswordBox>(view.FindName("HiddenPassword"));
                passwordBox.Password = "UI-test-password";
                button = Xunit.Assert.IsType<LoginSubmitButton>(view.FindName("LoginButton"));
                var peer = new ButtonAutomationPeer(button);
                Xunit.Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
            });

            Xunit.Assert.Equal(expectedRegion,
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5),
                    Xunit.TestContext.Current.CancellationToken));
            WpfTestHost.Run(() =>
            {
                var main = provider!.GetRequiredService<MainViewModel>();
                if (role == UserRole.Admin)
                    Xunit.Assert.IsType<AdminShellViewModel>(main.CurrentViewModel);
                else
                    Xunit.Assert.IsType<CustomerShellViewModel>(main.CurrentViewModel);
                Xunit.Assert.Null(button!.CommandParameter);
                Xunit.Assert.Empty(passwordBox!.Password);
            });
        }
        finally
        {
            WpfTestHost.Run(() =>
            {
                window?.Close();
                Application.Current.MainWindow = previousWindow;
                provider?.Dispose();
            });
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private sealed class TestUserRepository(User user) : IUserRepository
    {
        public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(username == user.Username ? user : null);
        }
    }

    private sealed class PendingUserRepository(Task<User?> result) : IUserRepository
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CallCount { get; private set; }
        public Task Entered => _entered.Task;

        public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
        {
            CallCount++;
            _entered.TrySetResult();
            return result;
        }
    }
}
