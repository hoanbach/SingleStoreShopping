using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using WpfPath = System.Windows.Shapes.Path;
using System.Windows.Threading;
using System.Windows.Automation;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;
using Supermarket.Core.Services;
using Supermarket.WPF;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Admin;
using Supermarket.WPF.Views.Customer;
using Supermarket.WPF.Views.Login;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class MvvmIntegrationTests
{
    [Xunit.Fact]
    public void AdminProductsRouteCreatesBoundCatalogViewWithoutSqlAtStartup()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext(services =>
            {
                services.AddSingleton<IProductRepository, EmptyProductRepository>();
                services.AddSingleton<ICategoryRepository, EmptyCategoryRepository>();
            });
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            var shell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
            context.Navigation.NavigateTo(PageRoute.AdminProducts);
            context.Window.UpdateLayout();
            var page = Xunit.Assert.IsType<ProductManagementView>(FindDescendant<ProductManagementView>(context.Window));
            var vm = Xunit.Assert.IsType<ProductManagementViewModel>(page.DataContext);
            Xunit.Assert.Same(vm, shell.CurrentPageViewModel);
            Xunit.Assert.True(vm.IsEmpty);
            var grid = Xunit.Assert.IsType<DataGrid>(page.FindName("ProductsGrid"));
            Xunit.Assert.Same(vm.Items, grid.ItemsSource);
            Xunit.Assert.False(BindingOperations.GetBindingExpression(grid, DataGrid.ItemsSourceProperty)!.HasError);
            shell.LogoutCommand.Execute(null);
            Xunit.Assert.Null(context.Session.CurrentUser);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
        });
    }

    [Xunit.Fact]
    public void CatalogDialogsLoadXamlAndShowApprovedMissingImageTile()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext(services =>
            {
                services.AddSingleton<IProductRepository, EmptyProductRepository>();
                services.AddSingleton<ICategoryRepository, EmptyCategoryRepository>();
            });
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            var category = new Category { CategoryId = 1, Name = "Rau củ" };
            var form = new ProductFormViewModel(null, [category]);
            var productDialog = new ProductFormDialog(form) { Owner = context.Window };
            productDialog.Show();
            productDialog.UpdateLayout();
            Xunit.Assert.Same(form, productDialog.DataContext);
            Xunit.Assert.Contains(FindDescendants<TextBlock>(productDialog),
                text => text.Text == "Chưa có ảnh" && text.Visibility == Visibility.Visible);
            Xunit.Assert.NotNull(productDialog.FindName("SaveButton"));
            productDialog.Close();

            using var categoryVm = new CategoryManagementViewModel(
                context.Provider.GetRequiredService<CategoryService>(),
                context.Provider.GetRequiredService<ProductService>());
            var categoryDialog = new CategoryManagementDialog(categoryVm) { Owner = context.Window };
            categoryDialog.Show();
            categoryDialog.UpdateLayout();
            Xunit.Assert.Same(categoryVm, categoryDialog.DataContext);
            categoryDialog.Close();
        });
    }

    [Xunit.Fact]
    public void LoginRegionShowsLoginViewWithWorkingBinding()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            var root = context.RootContent;
            Xunit.Assert.Same(context.Main, context.Window.DataContext);
            Xunit.Assert.Null(context.Main.CurrentViewModel);
            Xunit.Assert.Same(context.Main.Login, root.Content);
            var view = Xunit.Assert.IsType<LoginView>(FindDescendant<LoginView>(context.Window));
            Xunit.Assert.Same(context.Main.Login, view.DataContext);
            var username = Xunit.Assert.IsType<TextBox>(view.FindName("UsernameInput"));
            username.Text = "admin01";
            Xunit.Assert.Equal("admin01", context.Main.Login.Username);
            Xunit.Assert.False(BindingOperations.GetBindingExpression(username, TextBox.TextProperty)!.HasError);
            var loginButton = Xunit.Assert.IsType<LoginSubmitButton>(view.FindName("LoginButton"));
            Xunit.Assert.Same(context.Main.Login.LoginCommand, loginButton.Command);
            var binding = BindingOperations.GetBindingExpression(root, ContentControl.ContentProperty);
            Xunit.Assert.NotNull(binding);
            Xunit.Assert.False(binding.HasError);
        });
    }

    [Xunit.Fact]
    public void EnterSessionShowsCorrectDataTemplateAndPageNavigationKeepsShell()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            var changes = new List<string?>();
            context.Main.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            context.Window.UpdateLayout();

            var shell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
            Xunit.Assert.Same(shell, context.RootContent.Content);
            Xunit.Assert.Contains(nameof(MainViewModel.CurrentViewModel), changes);
            var view = Xunit.Assert.IsType<AdminShellView>(FindDescendant<AdminShellView>(context.Window));
            Xunit.Assert.Same(shell, view.DataContext);
            var pageHost = Xunit.Assert.IsType<ContentControl>(view.FindName("PageContent"));
            Xunit.Assert.Null(pageHost.Content);
            Xunit.Assert.False(BindingOperations.GetBindingExpression(pageHost, ContentControl.ContentProperty)!.HasError);

            var pageChanges = new List<string?>();
            shell.PropertyChanged += (_, e) => pageChanges.Add(e.PropertyName);
            context.Navigation.NavigateTo(PageRoute.AdminOrders);
            context.Navigation.NavigateTo(PageRoute.AdminOrderDetail, 17);
            Xunit.Assert.Same(shell, context.Main.CurrentViewModel);
            Xunit.Assert.Equal(PageRoute.AdminOrderDetail, shell.CurrentPage);
            Xunit.Assert.Equal(17, shell.CurrentOrderId);
            Xunit.Assert.Contains(nameof(SessionShellViewModel.CurrentPage), pageChanges);
            Xunit.Assert.Contains(nameof(SessionShellViewModel.CurrentOrderId), pageChanges);
            context.Navigation.GoBack();
            Xunit.Assert.Equal(PageRoute.AdminOrders, shell.CurrentPage);
            Xunit.Assert.Null(shell.CurrentOrderId);
        });
    }

    [Xunit.Fact]
    public void LogoutClearsSessionAndNewAccountGetsFreshCustomerShell()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            var oldShell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
            Xunit.Assert.True(oldShell.LogoutCommand.CanExecute(null));

            oldShell.LogoutCommand.Execute(null);
            oldShell.LogoutCommand.Execute(null);
            Xunit.Assert.Null(context.Session.CurrentUser);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
            Xunit.Assert.Same(context.Main.Login, context.RootContent.Content);
            Xunit.Assert.False(oldShell.LogoutCommand.CanExecute(null));

            context.Session.SetUser(Customer);
            context.Navigation.EnterSession();
            context.Window.UpdateLayout();
            var newShell = Xunit.Assert.IsType<CustomerShellViewModel>(context.Main.CurrentViewModel);
            var view = Xunit.Assert.IsType<CustomerShellView>(FindDescendant<CustomerShellView>(context.Window));
            Xunit.Assert.Same(newShell, view.DataContext);
            Xunit.Assert.NotSame(oldShell, newShell);
            Xunit.Assert.Equal(PageRoute.AdminDashboard, oldShell.CurrentPage);
            Xunit.Assert.Equal(PageRoute.CustomerShopping, newShell.CurrentPage);
            Xunit.Assert.True(newShell.LogoutCommand.CanExecute(null));
        });
    }

    [Xunit.Fact]
    public void DiKeepsSingletonsAndScopesShellsPerSession()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            Xunit.Assert.Same(context.Main, context.Provider.GetRequiredService<MainViewModel>());
            Xunit.Assert.Same(context.Navigation, context.Provider.GetRequiredService<INavigationService>());
            Xunit.Assert.Same(context.Session, context.Provider.GetRequiredService<IUserSession>());
            Xunit.Assert.Throws<InvalidOperationException>(() =>
                context.Provider.GetRequiredService<AdminShellViewModel>());

            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            using var scope = context.Provider.CreateScope();
            var first = scope.ServiceProvider.GetRequiredService<AdminShellViewModel>();
            Xunit.Assert.Same(first, scope.ServiceProvider.GetRequiredService<AdminShellViewModel>());
            Xunit.Assert.NotSame(first, context.Main.CurrentViewModel);
        });
    }

    [Xunit.Fact]
    public void FailedShellCreationDisposesScopeAndClearsSession()
    {
        WpfTestHost.Run(() =>
        {
            var probe = new DisposeProbe();
            using var context = new UiContext(services =>
            {
                services.Remove(services.Single(item => item.ServiceType == typeof(AdminShellViewModel)));
                services.AddScoped(_ => probe);
                services.AddScoped<AdminShellViewModel>(provider =>
                {
                    _ = provider.GetRequiredService<DisposeProbe>();
                    throw new InvalidOperationException("Shell test lỗi khi khởi tạo.");
                });
            });
            context.Session.SetUser(Admin);

            Xunit.Assert.Throws<InvalidOperationException>(context.Navigation.EnterSession);
            Xunit.Assert.True(probe.IsDisposed);
            Xunit.Assert.Null(context.Session.CurrentUser);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
            Xunit.Assert.Null(context.Main.CurrentViewModel);
        });
    }

    [Xunit.Fact]
    public void MainViewModelUnsubscribesOnProviderDisposal()
    {
        WpfTestHost.Run(() =>
        {
            var context = new UiContext();
            var main = context.Main;
            var changes = 0;
            main.PropertyChanged += (_, _) => changes++;
            context.Dispose();
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            Xunit.Assert.Null(main.CurrentViewModel);
            Xunit.Assert.Equal(0, changes);
        });
    }

    [Xunit.Fact]
    public void LogoutClosesActiveDialogAndCancelsItsConfirmation()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            var shell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
            var dialogs = context.Provider.GetRequiredService<IDialogService>();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                if (context.Window.OwnedWindows.Count == 0) return;
                timer.Stop();
                shell.LogoutCommand.Execute(null);
            };
            try
            {
                timer.Start();
                Xunit.Assert.False(dialogs.Confirm("Xác nhận", "Đóng khi đăng xuất?"));
                Xunit.Assert.Null(context.Session.CurrentUser);
                Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
                Xunit.Assert.Null(context.Main.CurrentViewModel);
            }
            finally
            {
                timer.Stop();
                dialogs.CloseOpenDialogs();
            }
        });
    }

    [Xunit.Fact]
    public void SuccessfulLogoutDisposesSessionScope()
    {
        WpfTestHost.Run(() =>
        {
            var probe = new DisposeProbe();
            using var context = new UiContext(services =>
            {
                services.Remove(services.Single(item => item.ServiceType == typeof(AdminShellViewModel)));
                services.AddScoped(_ => probe);
                services.AddScoped(provider =>
                {
                    _ = provider.GetRequiredService<DisposeProbe>();
                    return new AdminShellViewModel(
                        provider.GetRequiredService<INavigationService>(),
                        provider.GetRequiredService<IDialogService>(),
                        provider.GetRequiredService<IUserSession>());
                });
            });
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            Xunit.Assert.False(probe.IsDisposed);
            context.Main.CurrentViewModel!.LogoutCommand.Execute(null);
            Xunit.Assert.True(probe.IsDisposed);
        });
    }

    [Xunit.Fact]
    public void CustomerSidebarHasApprovedStructureTooltipsAndInteractionStyles()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            context.Session.SetUser(Customer);
            context.Navigation.EnterSession();
            context.Window.UpdateLayout();
            var view = Xunit.Assert.IsType<CustomerShellView>(FindDescendant<CustomerShellView>(context.Window));
            var sidebar = Xunit.Assert.IsType<Border>(view.FindName("Sidebar"));
            Xunit.Assert.Equal(80, sidebar.Width);
            Xunit.Assert.Equal(new CornerRadius(24), sidebar.CornerRadius);
            Xunit.Assert.Equal("#FF162A19", Xunit.Assert.IsType<SolidColorBrush>(sidebar.Background).Color.ToString());
            var logo = Xunit.Assert.IsType<Image>(view.FindName("LogoSlot"));
            Xunit.Assert.NotNull(logo.Source);

            var expected = new[]
            {
                ("ShoppingButton", "Trang mua sắm"),
                ("CartButton", "Giỏ hàng"),
                ("HistoryButton", "Lịch sử & Theo dõi đơn hàng"),
                ("LogoutButton", "Đăng xuất")
            };
            foreach (var (name, label) in expected)
            {
                var button = Xunit.Assert.IsType<Button>(view.FindName(name));
                var icon = Xunit.Assert.IsType<WpfPath>(button.Content);
                Xunit.Assert.NotNull(icon.Data);
                Xunit.Assert.Same(Application.Current.FindResource("SidebarGlyphStyle"), icon.Style);
                Xunit.Assert.Equal(label, AutomationProperties.GetName(button));
                Xunit.Assert.Equal(300, ToolTipService.GetInitialShowDelay(button));
                var tooltip = Xunit.Assert.IsType<ToolTip>(button.ToolTip);
                Xunit.Assert.Equal(label, tooltip.Content);
                Xunit.Assert.Same(Application.Current.FindResource("SidebarToolTipStyle"), tooltip.Style);
                Xunit.Assert.Equal(PlacementMode.Right, tooltip.Placement);
                Xunit.Assert.Equal(8, tooltip.HorizontalOffset);
                Xunit.Assert.Equal(14, tooltip.FontSize);
                Xunit.Assert.NotNull(button.FocusVisualStyle);
                button.ApplyTemplate();
                Xunit.Assert.Contains(button.Template.Triggers.OfType<Trigger>(),
                    trigger => trigger.Property == UIElement.IsMouseOverProperty);
                Xunit.Assert.Contains(button.Template.Triggers.OfType<Trigger>(),
                    trigger => trigger.Property == UIElement.IsKeyboardFocusedProperty);
                Xunit.Assert.Contains(button.Template.Triggers.OfType<Trigger>(),
                    trigger => trigger.Property == ButtonBase.IsPressedProperty);
            }

            Xunit.Assert.Equal(4, FindDescendants<Button>(sidebar).Count());
        });
    }

    [Xunit.Fact]
    public void CustomerSidebarCommandsKeepScopeAndLogoutResetsSession()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            context.Session.SetUser(Customer);
            context.Navigation.EnterSession();
            context.Window.UpdateLayout();
            var shell = Xunit.Assert.IsType<CustomerShellViewModel>(context.Main.CurrentViewModel);
            var view = Xunit.Assert.IsType<CustomerShellView>(FindDescendant<CustomerShellView>(context.Window));
            var shopping = Xunit.Assert.IsType<Button>(view.FindName("ShoppingButton"));
            var cart = Xunit.Assert.IsType<Button>(view.FindName("CartButton"));
            var history = Xunit.Assert.IsType<Button>(view.FindName("HistoryButton"));
            var logout = Xunit.Assert.IsType<Button>(view.FindName("LogoutButton"));
            Xunit.Assert.Same(shell.ShoppingCommand, shopping.Command);
            Xunit.Assert.Same(shell.CartCommand, cart.Command);
            Xunit.Assert.Same(shell.HistoryCommand, history.Command);
            Xunit.Assert.Same(shell.LogoutCommand, logout.Command);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(shopping.Background).Color.ToString());

            cart.Command.Execute(null);
            Xunit.Assert.Equal(PageRoute.CustomerCart, context.Navigation.CurrentPage);
            Xunit.Assert.Same(shell, context.Main.CurrentViewModel);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(cart.Background).Color.ToString());
            history.Command.Execute(null);
            Xunit.Assert.Equal(PageRoute.CustomerHistory, context.Navigation.CurrentPage);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(history.Background).Color.ToString());
            context.Navigation.NavigateTo(PageRoute.CustomerOrderDetail, 42);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(history.Background).Color.ToString());

            logout.Command.Execute(null);
            Xunit.Assert.Null(context.Session.CurrentUser);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
            Xunit.Assert.Null(context.Main.CurrentViewModel);
            Xunit.Assert.False(shell.CartCommand.CanExecute(null));
            shell.CartCommand.Execute(null);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
        });
    }

    [Xunit.Fact]
    public void AdminSidebarSharesStylesAndRoutesWithoutChangingScope()
    {
        WpfTestHost.Run(() =>
        {
            using var context = new UiContext();
            context.Session.SetUser(Admin);
            context.Navigation.EnterSession();
            context.Window.UpdateLayout();
            var shell = Xunit.Assert.IsType<AdminShellViewModel>(context.Main.CurrentViewModel);
            var view = Xunit.Assert.IsType<AdminShellView>(FindDescendant<AdminShellView>(context.Window));
            var sidebar = Xunit.Assert.IsType<Border>(view.FindName("Sidebar"));
            Xunit.Assert.Same(Application.Current.FindResource("SidebarFrameStyle"), sidebar.Style);
            Xunit.Assert.Equal(80, sidebar.Width);
            var logo = Xunit.Assert.IsType<Image>(view.FindName("LogoSlot"));
            Xunit.Assert.NotNull(logo.Source);
            Xunit.Assert.Equal("Aurafarming Store", AutomationProperties.GetName(logo));
            var expected = new[]
            {
                ("DashboardButton", "Dashboard", shell.DashboardCommand),
                ("ProductsButton", "Quản lý sản phẩm", shell.ProductsCommand),
                ("OrdersButton", "Quản lý đơn hàng", shell.OrdersCommand),
                ("LogoutButton", "Đăng xuất", shell.LogoutCommand)
            };
            foreach (var (name, label, command) in expected)
            {
                var button = Xunit.Assert.IsType<Button>(view.FindName(name));
                var icon = Xunit.Assert.IsType<WpfPath>(button.Content);
                Xunit.Assert.NotNull(icon.Data);
                Xunit.Assert.Same(Application.Current.FindResource("SidebarGlyphStyle"), icon.Style);
                Xunit.Assert.Same(command, button.Command);
                Xunit.Assert.Equal(label, AutomationProperties.GetName(button));
                Xunit.Assert.Equal(300, ToolTipService.GetInitialShowDelay(button));
                var tooltip = Xunit.Assert.IsType<ToolTip>(button.ToolTip);
                Xunit.Assert.Equal(label, tooltip.Content);
                Xunit.Assert.Same(Application.Current.FindResource("SidebarToolTipStyle"), tooltip.Style);
            }
            // Chỉ đếm nút trong vùng Sidebar, không tính các nút Notification overlay ở vùng nội dung.
            Xunit.Assert.Equal(4, FindDescendants<Button>(sidebar).Count());
            var dashboard = Xunit.Assert.IsType<Button>(view.FindName("DashboardButton"));
            var orders = Xunit.Assert.IsType<Button>(view.FindName("OrdersButton"));
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(dashboard.Background).Color.ToString());
            shell.ProductsCommand.Execute(null);
            Xunit.Assert.Equal(PageRoute.AdminProducts, context.Navigation.CurrentPage);
            shell.OrdersCommand.Execute(null);
            Xunit.Assert.Same(shell, context.Main.CurrentViewModel);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(orders.Background).Color.ToString());
            context.Navigation.NavigateTo(PageRoute.AdminOrderDetail, 7);
            Xunit.Assert.Equal("#FFFDF1D3", Xunit.Assert.IsType<SolidColorBrush>(orders.Background).Color.ToString());
            shell.LogoutCommand.Execute(null);
            Xunit.Assert.Equal(AppRegion.Login, context.Navigation.CurrentRegion);
            Xunit.Assert.Null(context.Session.CurrentUser);
            Xunit.Assert.False(shell.ProductsCommand.CanExecute(null));
        });
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var nested in FindDescendants<T>(child)) yield return nested;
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

    private static SessionUser Admin => new(1, "admin", "Quản trị thử nghiệm", UserRole.Admin);
    private static SessionUser Customer => new(2, "customer", "Khách hàng thử nghiệm", UserRole.Customer);

    private sealed class EmptyCategoryRepository : ICategoryRepository
    {
        public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Category>>([]);
        public Task<int> AddAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class EmptyProductRepository : IProductRepository
    {
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId,
            ProductStockFilter stockFilter, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProductListItem>>([]);
        public Task<Product?> GetByIdAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> AddAsync(Product product, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> UpdateAsync(Product product, int expectedStockQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscontinueAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class DisposeProbe : IDisposable
    {
        public bool IsDisposed { get; private set; }
        public void Dispose() => IsDisposed = true;
    }

    private sealed class UiContext : IDisposable
    {
        private readonly Window? _previousMainWindow;
        private bool _disposed;
        public ServiceProvider Provider { get; }
        public IUserSession Session { get; }
        public INavigationService Navigation { get; }
        public MainViewModel Main { get; }
        public MainWindow Window { get; }
        public ContentControl RootContent =>
            Xunit.Assert.IsType<ContentControl>(Window.FindName("RootContent"));

        public UiContext(Action<ServiceCollection>? configure = null)
        {
            _previousMainWindow = Application.Current.MainWindow;
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            configure?.Invoke(services);
            Provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            Session = Provider.GetRequiredService<IUserSession>();
            Navigation = Provider.GetRequiredService<INavigationService>();
            Window = Provider.GetRequiredService<MainWindow>();
            Main = Provider.GetRequiredService<MainViewModel>();
            Application.Current.MainWindow = Window;
            Window.Show();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Window.Close();
            Application.Current.MainWindow = _previousMainWindow;
            Provider.Dispose();
        }
    }
}
