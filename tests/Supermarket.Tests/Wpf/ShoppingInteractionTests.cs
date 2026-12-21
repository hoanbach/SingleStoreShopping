using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Tests.Customer;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ShoppingInteractionTests
{
    [Xunit.Fact]
    public async Task AddAndDetailAreSeparateAndCardsWrapWithoutBindingErrors()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
        var (session, navigation) = ShoppingLoadingTests.CreateSession();
        var detail = new CountingDetail();
        ShoppingViewModel vm = null!;
        ShoppingView view = null!;
        Window window = null!;
        Task load = Task.CompletedTask;
        var errors = new BindingErrors();
        WpfTestHost.Run(() =>
        {
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            vm = ShoppingLoadingTests.CreateViewModel(repository, session, navigation, detail);
            view = new ShoppingView { DataContext = vm };
            window = new Window { Content = view, Width = 1280, Height = 760, Left = -20000, Top = -20000,
                ShowInTaskbar = false, ShowActivated = false };
            window.Show(); load = vm.LoadAsync();
        });
        try
        {
            await load.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                window.UpdateLayout();
                var cards = (ItemsControl)view.FindName("ProductCards");
                var first = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromIndex(0);
                var third = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromIndex(2);
                Xunit.Assert.Equal(first.TransformToAncestor(cards).Transform(new Point()).Y,
                    third.TransformToAncestor(cards).Transform(new Point()).Y);
                var banner = (Border)view.FindName("ShoppingBanner");
                Xunit.Assert.Equal(24, Xunit.Assert.IsType<RectangleGeometry>(banner.Clip).RadiusX);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<Border>(banner), b => b.Background is LinearGradientBrush);
                var buttons = ShoppingFilteringTests.Descendants<Button>(cards).ToArray();
                Xunit.Assert.Equal(2, buttons.Count(b => AutomationProperties.GetName(b) == "Xem chi tiết Cà rốt"));
                Xunit.Assert.False(buttons.Single(b => AutomationProperties.GetName(b) == "Thêm Cam vào giỏ").IsEnabled);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(cards), t => t.Text == "15.000đ");
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(cards), t => t.Text == "Hết hàng" && t.Visibility == Visibility.Visible);
                Invoke(buttons.Single(b => AutomationProperties.GetName(b) == "Thêm Cà rốt vào giỏ"));
            });
            await WaitUntilAsync(() => repository.AddCalls == 1);
            Task addTask = Task.CompletedTask;
            WpfTestHost.Run(() => addTask = vm.AddCommand.ExecutionTask ?? Task.CompletedTask);
            await addTask.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            Xunit.Assert.Equal(0, detail.Calls);
            WpfTestHost.Run(() =>
            {
                var cards = (ItemsControl)view.FindName("ProductCards");
                Invoke(ShoppingFilteringTests.Descendants<Button>(cards).First(b => AutomationProperties.GetName(b) == "Xem chi tiết Cà rốt"));
            });
            await WaitUntilAsync(() => detail.Calls == 1);
            Xunit.Assert.Equal(1, repository.AddCalls);
            WpfTestHost.Run(() =>
            {
                window.Width = 788; window.UpdateLayout();
                var cards = (ItemsControl)view.FindName("ProductCards");
                var first = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromIndex(0);
                var second = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromIndex(1);
                var third = (ContentPresenter)cards.ItemContainerGenerator.ContainerFromIndex(2);
                Xunit.Assert.Equal(first.TransformToAncestor(cards).Transform(new Point()).Y,
                    second.TransformToAncestor(cards).Transform(new Point()).Y);
                Xunit.Assert.True(third.TransformToAncestor(cards).Transform(new Point()).Y >
                    first.TransformToAncestor(cards).Transform(new Point()).Y);
                Xunit.Assert.Empty(errors.Messages);
            });
        }
        finally
        {
            WpfTestHost.Run(() =>
            {
                vm.Dispose(); window.Close();
                PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
            });
        }
    }

    [Xunit.Fact]
    public async Task EnterSessionAndReturnToShoppingLoadOnlyOncePerEntry()
    {
        var repository = new ObservedShoppingRepositories { DelayMilliseconds = 10 };
        ServiceProvider provider = null!;
        MainViewModel main = null!;
        INavigationService navigation = null!;
        ShoppingViewModel vm = null!;
        WpfTestHost.Run(() =>
        {
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            services.AddSingleton<IProductRepository>(repository);
            services.AddSingleton<ICategoryRepository>(repository);
            services.AddSingleton<ICartRepository>(repository);
            provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            main = provider.GetRequiredService<MainViewModel>();
            provider.GetRequiredService<IUserSession>().SetUser(new SessionUser(2, "customer", "Customer", UserRole.Customer));
            navigation = provider.GetRequiredService<INavigationService>();
            navigation.EnterSession();
            vm = Xunit.Assert.IsType<ShoppingViewModel>(main.CurrentViewModel!.CurrentPageViewModel);
        });
        try
        {
            await ShoppingLoadingTests.WaitForIdleAsync(vm);
            Xunit.Assert.Equal(1, repository.CategoryCalls); Xunit.Assert.Equal(1, repository.ProductCalls);
            WpfTestHost.Run(() =>
            {
                navigation.NavigateTo(PageRoute.CustomerHistory);
                navigation.NavigateTo(PageRoute.CustomerShopping);
            });
            await ShoppingLoadingTests.WaitForIdleAsync(vm);
            Xunit.Assert.Equal(2, repository.CategoryCalls); Xunit.Assert.Equal(2, repository.ProductCalls);
        }
        finally { WpfTestHost.Run(provider.Dispose); }
    }

    private static void Invoke(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();

    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!predicate()) await Task.Delay(5, timeout.Token);
    }

    private sealed class CountingDetail : IProductDetailDialogService
    {
        public int Calls { get; private set; }
        public int? Show(ShoppingProduct product) { Calls++; return null; }
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
