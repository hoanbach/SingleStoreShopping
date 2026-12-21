using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Customer;
using Supermarket.Tests.Database;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ShoppingFilteringTests(Xunit.ITestOutputHelper output)
{
    [Xunit.Fact]
    public async Task BoundCategorySelectionDoesNotReloadItself()
    {
        var observed = new ObservedShoppingRepositories();
        await CheckSelectionAsync(observed, TimeSpan.FromMilliseconds(400));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task BoundCategorySelectionWithSqlTestDatabase()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var observed = new ObservedShoppingRepositories
        {
            ProductSource = new ProductRepository(() => factory),
            CategorySource = new CategoryRepository(() => factory),
            CartSource = new CartRepository(() => factory)
        };
        await CheckSelectionAsync(observed, TimeSpan.FromMilliseconds(400));
    }

    private async Task CheckSelectionAsync(ObservedShoppingRepositories observed, TimeSpan idle)
    {
        ShoppingViewModel vm = null!;
        Window window = null!;
        ListBox selector = null!;
        Task initialLoad = Task.CompletedTask;
        var stopwatch = Stopwatch.StartNew();
        WpfTestHost.Run(() =>
        {
            var session = new UserSession();
            session.SetUser(new SessionUser(2, "customer", "Khách hàng", UserRole.Customer));
            var navigation = new NavigationService(session);
            navigation.EnterSession();
            vm = new ShoppingViewModel(new CustomerCatalogService(observed, observed, session),
                new CartService(observed, session), new DetailDialog(), navigation, session);
            var view = new ShoppingView { DataContext = vm };
            window = new Window { Content = view, Width = 1280, Height = 760, Left = -20000, Top = -20000,
                ShowInTaskbar = false, ShowActivated = false };
            window.Show();
            window.UpdateLayout();
            selector = Descendants<ListBox>(view).Single();
            initialLoad = vm.LoadAsync();
        });
        try
        {
            await initialLoad.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            var initialMilliseconds = stopwatch.ElapsedMilliseconds;
            if (observed.ProductSource is not null)
                WpfTestHost.Run(() => SaveRendering(window));
            var settled = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            stopwatch.Restart();
            WpfTestHost.Run(() =>
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(vm.IsBusy) && !vm.IsBusy) settled.TrySetResult(stopwatch.ElapsedMilliseconds);
                };
                selector.SelectedItem = vm.Categories.First(c => c.Name == "Rau củ");
            });
            var filterMilliseconds = await settled.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            await Task.Delay(idle, Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                output.WriteLine($"Initial={initialMilliseconds}ms; filter settled={filterMilliseconds}ms; selection observation={stopwatch.ElapsedMilliseconds}ms; " +
                    $"categories={observed.CategoryCalls}; products={observed.ProductCalls}; cart={observed.CartCalls}; " +
                    $"selected={vm.SelectedCategory?.Name}; busy={vm.IsBusy}");
                Xunit.Assert.Equal("Rau củ", vm.SelectedCategory?.Name);
                Xunit.Assert.Equal(1, observed.CategoryCalls);
                Xunit.Assert.Equal(2, observed.ProductCalls);
                Xunit.Assert.Equal(1, observed.CartCalls);
                Xunit.Assert.False(vm.IsBusy);
            });
        }
        finally { WpfTestHost.Run(() => { vm.Dispose(); window.Close(); }); }
    }

    private static void SaveRendering(Window window)
    {
        window.UpdateLayout();
        var view = (ShoppingView)window.Content;
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var folder = Path.Combine(AppContext.BaseDirectory, "TestResults");
        Directory.CreateDirectory(folder);
        using var stream = File.Create(Path.Combine(folder, "shopping-refinement.png"));
        encoder.Save(stream);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task TwentyCategoryChangesThenThirtySecondsIdleDoNotReloadMetadataOrCart()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var observed = new ObservedShoppingRepositories
        {
            ProductSource = new ProductRepository(() => factory), CategorySource = new CategoryRepository(() => factory),
            CartSource = new CartRepository(() => factory)
        };
        ShoppingViewModel vm = null!;
        Window window = null!;
        ListBox selector = null!;
        Task initial = Task.CompletedTask;
        var session = new UserSession();
        var navigation = new NavigationService(session);
        WpfTestHost.Run(() =>
        {
            session.SetUser(new SessionUser(2, "customer", "Customer", UserRole.Customer));
            navigation.EnterSession();
            vm = new ShoppingViewModel(new CustomerCatalogService(observed, observed, session),
                new CartService(observed, session), new DetailDialog(), navigation, session);
            var view = new ShoppingView { DataContext = vm };
            window = new Window { Content = view, Width = 1280, Height = 760, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            window.Show(); window.UpdateLayout();
            selector = Descendants<ListBox>(view).Single();
            initial = vm.LoadAsync();
        });
        try
        {
            await initial.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            var categories = vm.Categories;
            var cart = vm.CartPreviewLines;
            var options = new[] { vm.Categories[0], vm.Categories.Single(c => c.Name == "Rau củ"),
                vm.Categories.Single(c => c.Name == "Trái cây") };
            var timings = new List<long>();
            for (var i = 0; i < 20; i++)
            {
                var watch = Stopwatch.StartNew();
                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                System.ComponentModel.PropertyChangedEventHandler listener = (_, e) =>
                {
                    if (e.PropertyName == nameof(vm.IsBusy) && !vm.IsBusy) completion.TrySetResult();
                };
                WpfTestHost.Run(() =>
                {
                    vm.PropertyChanged += listener;
                    selector.SelectedItem = options[(i + 1) % options.Length];
                });
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
                timings.Add(watch.ElapsedMilliseconds);
                WpfTestHost.Run(() =>
                {
                    vm.PropertyChanged -= listener;
                    for (var repeat = 0; repeat < 5; repeat++) vm.SelectedCategory = vm.SelectedCategory;
                });
            }
            var callsBeforeIdle = observed.ProductCalls;
            // Kiểm tra thời gian thật theo yêu cầu nghiệm thu, không thay bằng clock giả hoặc giảm xuống vài ms.
            await Task.Delay(TimeSpan.FromSeconds(30), Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                output.WriteLine($"20 category changes: min={timings.Min()}ms, max={timings.Max()}ms, avg={timings.Average():F1}ms; " +
                    $"queries categories={observed.CategoryCalls}, products={observed.ProductCalls}, cart={observed.CartCalls}; idle30s added={observed.ProductCalls - callsBeforeIdle}");
                Xunit.Assert.Equal(21, observed.ProductCalls);
                Xunit.Assert.Equal(callsBeforeIdle, observed.ProductCalls);
                Xunit.Assert.Equal(1, observed.CategoryCalls); Xunit.Assert.Equal(1, observed.CartCalls);
                Xunit.Assert.Same(categories, vm.Categories); Xunit.Assert.Same(cart, vm.CartPreviewLines);
                Xunit.Assert.False(vm.IsBusy);
                navigation.NavigateTo(PageRoute.CustomerCart); vm.CancelPendingLoad();
                navigation.NavigateTo(PageRoute.CustomerShopping);
                initial = vm.LoadAsync();
            });
            await initial.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            Xunit.Assert.Equal(2, observed.CategoryCalls); Xunit.Assert.Equal(2, observed.CartCalls);
            Xunit.Assert.Equal(22, observed.ProductCalls);
        }
        finally { WpfTestHost.Run(() => { vm.Dispose(); window.Close(); }); }
    }

    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private sealed class DetailDialog : IProductDetailDialogService
    {
        public int? Show(ShoppingProduct product) => null;
    }
}
