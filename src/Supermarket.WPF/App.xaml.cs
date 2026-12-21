using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Data;
using Supermarket.Infrastructure.Mqtt;
using Supermarket.Infrastructure.Outbox;
using Supermarket.Infrastructure.Repositories;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.ViewModels.Login;
using AdminOrderDetailViewModel = Supermarket.WPF.ViewModels.Admin.OrderDetailViewModel;
using CustomerOrderDetailViewModel = Supermarket.WPF.ViewModels.Customer.OrderDetailViewModel;

namespace Supermarket.WPF;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // App là composition root; chỉ đăng ký cửa sổ đã có, nghiệp vụ sẽ bổ sung đúng milestone.
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        MainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    internal static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<MainWindow>();
        // Một phiên RAM dùng chung cho toàn ứng dụng; không mở SQL khi đăng ký.
        services.AddSingleton<IUserSession, UserSession>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
        services.AddSingleton<IDialogService>(provider => new DialogService(
            provider.GetRequiredService<IUserSession>(), () => Current.MainWindow));
        services.AddSingleton<ICatalogDialogService>(provider => new CatalogDialogService(
            provider.GetRequiredService<INavigationService>(), provider.GetRequiredService<IUserSession>(),
            () => Current.MainWindow));
        services.AddSingleton<IProductDetailDialogService>(provider => new ProductDetailDialogService(
            provider.GetRequiredService<IUserSession>(), provider.GetRequiredService<INavigationService>(),
            () => Current.MainWindow));
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<LoginViewModel>();
        services.AddScoped<AdminShellViewModel>();
        services.AddScoped<AdminNotificationViewModel>();
        services.AddScoped<ProductManagementViewModel>();
        services.AddScoped<OrderManagementViewModel>();
        services.AddScoped<AdminOrderDetailViewModel>();
        services.AddScoped<CustomerShellViewModel>();
        services.AddScoped<ShoppingViewModel>();
        services.AddScoped<CartViewModel>();
        services.AddScoped<CheckoutService>();
        services.AddScoped<OrderHistoryViewModel>();
        services.AddScoped<CustomerOrderDetailViewModel>();
        services.AddScoped<ICheckoutDialogService>(provider => new CheckoutDialogService(
            provider.GetRequiredService<CheckoutService>(), provider.GetRequiredService<IUserSession>(),
            provider.GetRequiredService<INavigationService>(), () => Current.MainWindow));
        // Đăng ký factory, chưa đọc cấu hình hoặc kết nối SQL khi mở giao diện.
        services.AddSingleton(_ => SqlConnectionFactory.FromEnvironment("SUPERMARKET_DB_CONNECTION_STRING"));
        services.AddSingleton<Func<SqlConnectionFactory>>(provider =>
            () => provider.GetRequiredService<SqlConnectionFactory>());
        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<AuthService>();
        services.AddSingleton<IProductRepository, ProductRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<ICartRepository, CartRepository>();
        // Đọc cấu hình MQTT Publisher và Subscriber từ biến môi trường (không mở kết nối SQL/MQTT ở bước khởi tạo DI).
        var mqttOptions = MqttPublisherOptions.FromEnvironment();
        var mqttSubscriberOptions = MqttSubscriberOptions.FromEnvironment();
        services.AddSingleton(mqttOptions);
        services.AddSingleton(mqttSubscriberOptions);
        services.AddSingleton(new OutboxDispatcherOptions());
        services.AddSingleton(new OutboxRetryPolicy());
        services.AddSingleton(_ => new OutboxSqlWriter(mqttOptions.Environment));
        services.AddSingleton<IOutboxRepository, OutboxRepository>();
        services.AddSingleton<IMqttOrderPublisher, MqttNetOrderPublisher>();
        services.AddSingleton<IOutboxDispatcher, OutboxDispatcher>();
        services.AddSingleton<IAdminOrderEventSubscriber, MqttNetAdminOrderSubscriber>();
        services.AddSingleton<IOrderRepository, OrderRepository>();
        services.AddSingleton<IPaymentSimulator, PaymentSimulator>();
        services.AddSingleton<ProductService>();
        services.AddSingleton<CategoryService>();
        services.AddSingleton<CustomerCatalogService>();
        services.AddSingleton<CartService>();
        services.AddSingleton<OrderService>();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_serviceProvider is not null)
        {
            try
            {
                var dispatcher = _serviceProvider.GetService<IOutboxDispatcher>();
                if (dispatcher is not null)
                {
                    using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    dispatcher.StopAsync(stopCts.Token).GetAwaiter().GetResult();
                }

                var subscriber = _serviceProvider.GetService<IAdminOrderEventSubscriber>();
                if (subscriber is not null)
                {
                    using var subStopCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    subscriber.StopAsync(subStopCts.Token).GetAwaiter().GetResult();
                }
            }
            catch
            {
                // Bảo đảm ứng dụng thoát sạch kể cả khi broker đang offline.
            }

            _serviceProvider.Dispose();
        }
        base.OnExit(e);
    }
}
