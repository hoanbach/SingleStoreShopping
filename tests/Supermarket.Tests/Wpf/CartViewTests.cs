using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Supermarket.Core.Services;
using Supermarket.Infrastructure.Repositories;
using Supermarket.Tests.Customer;
using Supermarket.Tests.Database;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class CartViewTests
{
    [Xunit.Fact]
    public async Task BoundCartSupportsButtonsEnterEscapeAndLostFocusWithoutCheckoutOrBindingErrors()
    {
        var repository = new CartTestRepository();
        var (session, navigation) = ShoppingLoadingTests.CreateSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        CartViewModel vm = null!; CartView view = null!; Window window = null!;
        Task load = Task.CompletedTask;
        var errors = new BindingErrors();
        WpfTestHost.Run(() =>
        {
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            vm = new CartViewModel(new CartService(repository, session), navigation, session);
            view = new CartView { DataContext = vm };
            window = new Window { Content = view, Width = 1280, Height = 760, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            window.Show(); load = vm.LoadAsync();
        });
        try
        {
            await load.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                window.UpdateLayout();
                Xunit.Assert.False(((Button)view.FindName("CheckoutButton")).IsEnabled);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(view), t => t.Text == "30.000đ");
                Invoke(FindButton(view, "Tăng số lượng Cà rốt"));
            });
            await WaitUntilAsync(() => !vm.IsWriting && vm.Lines[0].Quantity == 3);
            WpfTestHost.Run(() =>
            {
                var input = ShoppingFilteringTests.Descendants<TextBox>(view).Single();
                input.Text = "4";
                RaiseKey(input, Key.Enter);
            });
            await WaitUntilAsync(() => !vm.IsWriting && vm.Lines[0].Quantity == 4);
            WpfTestHost.Run(() =>
            {
                var input = ShoppingFilteringTests.Descendants<TextBox>(view).Single();
                input.Text = "0"; RaiseKey(input, Key.Escape);
                Xunit.Assert.Equal("4", input.Text);
                input.Text = "2";
                input.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, input, window)
                    { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            });
            await WaitUntilAsync(() => !vm.IsWriting && vm.Lines[0].Quantity == 2);
            WpfTestHost.Run(() =>
            {
                window.Width = 900; window.Height = 600; window.UpdateLayout();
                var rows = (ItemsControl)view.FindName("CartRows");
                Xunit.Assert.True(rows.ActualHeight > 0);
                var summary = (ScrollViewer)view.FindName("CartSummaryScroll");
                Xunit.Assert.True(summary.ViewportHeight > 0);
                Invoke(FindButton(view, "Xóa Cà rốt khỏi giỏ"));
            });
            await WaitUntilAsync(() => !vm.IsWriting && vm.IsEmpty);
            WpfTestHost.Run(() =>
            {
                Xunit.Assert.Equal(0m, vm.Total); Xunit.Assert.Equal(0, vm.ItemCount);
                Xunit.Assert.Empty(errors.Messages);
            });
        }
        finally { WpfTestHost.Run(() => { vm.Dispose(); window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }); }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Integration")]
    public async Task CartRendersSqlTestDataWithThumbnailResources()
    {
        var factory = TestDatabaseGuard.FromConfigurationOrSkip();
        var (session, navigation) = ShoppingLoadingTests.CreateSession(); navigation.NavigateTo(PageRoute.CustomerCart);
        CartViewModel vm = null!; CartView view = null!; Window window = null!;
        Task load = Task.CompletedTask;
        WpfTestHost.Run(() =>
        {
            vm = new CartViewModel(new CartService(new CartRepository(() => factory), session), navigation, session);
            view = new CartView { DataContext = vm };
            window = new Window { Content = view, Width = 1280, Height = 760, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            window.Show(); load = vm.LoadAsync();
        });
        try
        {
            await load.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                window.UpdateLayout();
                Xunit.Assert.Null(vm.ErrorMessage); Xunit.Assert.False(vm.IsBusy);
                Xunit.Assert.Equal(vm.Lines.Sum(line => line.LineTotal), vm.Total);
                var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var folder = Path.Combine(AppContext.BaseDirectory, "TestResults"); Directory.CreateDirectory(folder);
                using var stream = File.Create(Path.Combine(folder, "m08-cart.png")); encoder.Save(stream);
            });
        }
        finally { WpfTestHost.Run(() => { vm.Dispose(); window.Close(); }); }
    }

    private static Button FindButton(DependencyObject view, string name) =>
        ShoppingFilteringTests.Descendants<Button>(view).Single(button => AutomationProperties.GetName(button) == name);
    private static void Invoke(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
    private static void RaiseKey(TextBox input, Key key) => input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
        PresentationSource.FromVisual(input), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!predicate()) await Task.Delay(5, timeout.Token);
    }
    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
