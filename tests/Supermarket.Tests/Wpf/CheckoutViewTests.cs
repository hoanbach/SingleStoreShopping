using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Tests.Customer;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
[Xunit.Trait("Category", "Unit")]
public sealed class CheckoutViewTests
{
    [Xunit.Fact]
    public async Task CheckoutBindsRealControlsAndResourcesWithoutErrorsAtNormalAndMinimumSize()
    {
        var f = new CheckoutTestContext(); CheckoutViewModel vm = null!; CheckoutDialog dialog = null!;
        var errors = new BindingErrors();
        WpfTestHost.Run(() =>
        {
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            vm = new CheckoutViewModel(f.Service, f.Session);
            dialog = new CheckoutDialog(vm) { Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            dialog.Show();
        });
        try
        {
            await WaitUntilAsync(() => !vm.IsBusy && vm.Lines.Count == 1);
            Task confirm = Task.CompletedTask;
            WpfTestHost.Run(() =>
            {
                dialog.UpdateLayout(); Xunit.Assert.Same(vm, dialog.DataContext);
                Xunit.Assert.True(((Button)dialog.FindName("ConfirmOrderButton")).IsEnabled);
                Xunit.Assert.True(((Button)dialog.FindName("ConfirmOrderButton")).IsDefault);
                Xunit.Assert.True(((Button)dialog.FindName("CheckoutBackButton")).IsCancel);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(dialog), text => text.Text == "30.000đ");
                Xunit.Assert.Single(((ItemsControl)dialog.FindName("CheckoutRows")).Items.Cast<object>());
                dialog.Width = 820; dialog.Height = 560; dialog.UpdateLayout();
                Xunit.Assert.True(((ItemsControl)dialog.FindName("CheckoutRows")).ActualHeight > 0);
                var bitmap = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(dialog);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var folder = Path.Combine(AppContext.BaseDirectory, "TestResults"); Directory.CreateDirectory(folder);
                using (var stream = File.Create(Path.Combine(folder, "m09-checkout.png"))) encoder.Save(stream);
                confirm = vm.ConfirmCommand.ExecuteAsync(null);
            });
            await confirm.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
            WpfTestHost.Run(() =>
            {
                dialog.UpdateLayout(); Xunit.Assert.True(vm.IsSuccessful);
                Xunit.Assert.Equal(Visibility.Visible, ((Button)dialog.FindName("ViewOrderButton")).Visibility);
                Xunit.Assert.Equal(Visibility.Collapsed, ((Button)dialog.FindName("ConfirmOrderButton")).Visibility);
                Xunit.Assert.Empty(errors.Messages);
            });
        }
        finally { WpfTestHost.Run(() => { dialog.Close(); vm.Dispose(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }); }
    }

    [Xunit.Fact]
    public void ModalHasOwnerAndLogoutCancelsPendingLoadBeforeClosingWithoutApplyingOldSession()
    {
        WpfTestHost.Run(() =>
        {
            var f = new CheckoutTestContext(); var navigation = new NavigationService(f.Session); navigation.EnterSession(); navigation.NavigateTo(PageRoute.CustomerCart);
            var pending = new TaskCompletionSource<IReadOnlyList<CartLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Rows.Read = _ => pending.Task;
            var owner = new Window { Width = 900, Height = 650, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            owner.Show();
            using var service = new CheckoutDialogService(f.Service, f.Session, navigation, () => owner);
            Exception? callbackFailure = null; var checkedOwner = false;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                try
                {
                    var dialog = Application.Current.Windows.OfType<CheckoutDialog>().Single();
                    Xunit.Assert.Same(owner, dialog.Owner);
                    Xunit.Assert.False(IsWindowEnabled(new WindowInteropHelper(owner).Handle)); checkedOwner = true;
                    f.Session.Clear(); navigation.ResetToLogin(); pending.TrySetResult([]);
                }
                catch (Exception error)
                {
                    callbackFailure = error; pending.TrySetResult([]);
                    foreach (var dialog in Application.Current.Windows.OfType<CheckoutDialog>().ToArray()) dialog.Close();
                }
            }));
            try
            {
                Xunit.Assert.Null(service.Show());
                if (callbackFailure is not null) throw callbackFailure;
                Xunit.Assert.True(checkedOwner); Xunit.Assert.True(IsWindowEnabled(new WindowInteropHelper(owner).Handle)); Xunit.Assert.Equal(0, f.Orders.Writes);
                Xunit.Assert.Empty(Application.Current.Windows.OfType<CheckoutDialog>());
            }
            finally { owner.Close(); }
        });
    }

    [Xunit.Fact]
    public async Task ReadOnlyOrderDetailTemplateResolvesAndDisplaysSnapshotValues()
    {
        var f = new CheckoutTestContext(); var navigation = new NavigationService(f.Session); navigation.EnterSession(); navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        using var vm = new OrderDetailViewModel(f.Service, navigation, f.Session); await vm.LoadAsync();
        WpfTestHost.Run(() =>
        {
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var content = new ContentControl { Content = vm };
            var window = new Window { Content = content, Width = 1000, Height = 700, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            try
            {
                window.Show(); window.UpdateLayout();
                var view = ShoppingFilteringTests.Descendants<OrderDetailView>(content).Single();
                Xunit.Assert.Same(vm, view.DataContext);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(view), text => text.Text == "Đơn hàng #41");
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(view), text => text.Text == "30.000đ");
                Xunit.Assert.Empty(errors.Messages);
            }
            finally { window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }
    [Xunit.Theory]
    [Xunit.InlineData(OrderStatus.Pending, "Chờ xác nhận", 0)]
    [Xunit.InlineData(OrderStatus.Confirmed, "Đã xác nhận", 1)]
    [Xunit.InlineData(OrderStatus.Completed, "Đã hoàn tất", 2)]
    public async Task OrderDetailRendersThumbnailsFallbackAndActualProgressAtTwoSizes(OrderStatus status, string label, int past)
    {
        var f = new CheckoutTestContext();
        var navigation = new NavigationService(f.Session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        byte[] image = [];
        WpfTestHost.Run(() => image = ShoppingImageCacheTests.CreateImage(116));
        var receipt = CheckoutTestContext.Receipt() with
        {
            Status = status, TotalAmount = 500000m,
            Lines =
            [
                new(1, "Cam sành", 35000m, 4) { ImageData = image },
                new(2, "Gạo ST25", 30000m, 6),
                new(3, "Nước mắm truyền thống", 45000m, 2) { ImageData = [1, 2] },
                new(4, "Xà lách xoăn", 15000m, 6)
            ]
        };
        f.Orders.Read = (_, _, _) => Task.FromResult<OrderReceipt?>(receipt);
        using var vm = new OrderDetailViewModel(f.Service, navigation, f.Session);
        await vm.LoadAsync();
        Xunit.Assert.Equal(label, Xunit.Assert.Single(vm.Steps, step => step.IsCurrent).Label);
        Xunit.Assert.Equal(past, vm.Steps.Count(step => step.IsPast));
        Xunit.Assert.True(vm.Images[1]!.IsFrozen);
        Xunit.Assert.Null(vm.Images[3]);
        WpfTestHost.Run(() =>
        {
            var errors = new BindingErrors();
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var view = new OrderDetailView { DataContext = vm };
            var window = new Window { Content = view, Left = -20000, Top = -20000, ShowInTaskbar = false,
                ShowActivated = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            try
            {
                // Diện tích nội dung sau khi trừ sidebar và khung cửa sổ Windows.
                foreach (var (width, height) in new[] { (1152, 720), (772, 560) })
                {
                    window.Width = width;
                    window.Height = height;
                    if (!window.IsVisible) window.Show();
                    window.UpdateLayout();
                    var products = (ScrollViewer)view.FindName("ProductScroll");
                    var info = (ScrollViewer)view.FindName("InfoScroll");
                    var total = (Border)view.FindName("TotalBar");
                    Xunit.Assert.Equal(label, ((TextBlock)view.FindName("StatusBadge")).Text);
                    Xunit.Assert.True(products.ActualHeight > 0 && products.ActualWidth > 0);
                    Xunit.Assert.True(products.TranslatePoint(new Point(products.ActualWidth, 0), view).X < info.TranslatePoint(new Point(), view).X);
                    Xunit.Assert.True(total.TranslatePoint(new Point(0, total.ActualHeight), view).Y <= view.ActualHeight);
                    var texts = ShoppingFilteringTests.Descendants<TextBlock>(view).Select(t => t.Text).ToArray();
                    Xunit.Assert.Contains("500.000đ", texts);
                    Xunit.Assert.Contains("35.000đ", texts);
                    Xunit.Assert.Contains("140.000đ", texts);
                    Xunit.Assert.Contains("×4", texts);
                    Xunit.Assert.Contains("Đã thanh toán (mô phỏng)", texts);
                    Xunit.Assert.Contains("#41", texts);
                    Xunit.Assert.Single(ShoppingFilteringTests.Descendants<Image>(products), i => i.Source == vm.Images[1]);
                    Xunit.Assert.Equal(3, ShoppingFilteringTests.Descendants<System.Windows.Shapes.Path>(products)
                        .Count(p => p.Name == "Placeholder" && p.Visibility == Visibility.Visible));
                    if (status == OrderStatus.Confirmed)
                    {
                        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(view);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "TestResults"));
                        using var file = File.Create(Path.Combine(folder.FullName, $"m09-order-{width}.png"));
                        encoder.Save(file);
                    }
                }
                Xunit.Assert.Empty(errors.Messages);
            }
            finally { window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
        navigation.NavigateTo(PageRoute.CustomerShopping);
        vm.CancelPendingLoad();
        Xunit.Assert.Empty(vm.Images);
        Xunit.Assert.Empty(vm.Steps);
    }

    [Xunit.Fact]
    public async Task RefreshClearsOldOrderAndLongContentRemainsScrollableWithTotalVisible()
    {
        var f = new CheckoutTestContext();
        var navigation = new NavigationService(f.Session);
        navigation.EnterSession();
        navigation.NavigateTo(PageRoute.CustomerOrderDetail, 41);
        var lines = Enumerable.Range(1, 12)
            .Select(i => new OrderReceiptLine(i, new string('A', 150), 100000m, 2)).ToArray();
        var receipt = CheckoutTestContext.Receipt() with
        {
            Lines = lines, TotalAmount = lines.Sum(line => line.LineTotal), CustomerName = new string('B', 100)
        };
        f.Orders.Read = (_, _, _) => Task.FromResult<OrderReceipt?>(receipt);
        using var vm = new OrderDetailViewModel(f.Service, navigation, f.Session);
        var errors = new BindingErrors();
        Window window = null!;
        OrderDetailView view = null!;
        WpfTestHost.Run(() =>
        {
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            view = new OrderDetailView { DataContext = vm };
            window = new Window { Content = view, Left = -20000, Top = -20000, ShowInTaskbar = false,
                ShowActivated = false, Width = 788, Height = 600 };
            window.Show();
        });
        try
        {
            // Đổi dữ liệu từ dispatcher giống luồng điều hướng thật, chờ binding rồi mới đo bố cục.
            var token = Xunit.TestContext.Current.CancellationToken;
            await view.Dispatcher.InvokeAsync(vm.LoadAsync, DispatcherPriority.Normal, token).Task.Unwrap();
            await view.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle, token);
            WpfTestHost.Run(() =>
            {
                window.UpdateLayout();
                var products = (ScrollViewer)view.FindName("ProductScroll");
                var info = (ScrollViewer)view.FindName("InfoScroll");
                Xunit.Assert.True(products.ScrollableHeight > 0);
                Xunit.Assert.True(info.ScrollableHeight > 0);
                products.ScrollToEnd();
                info.ScrollToEnd();
                window.UpdateLayout();
                Xunit.Assert.True(((Border)view.FindName("TotalBar")).IsVisible);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(view), text => text.Text == "2.400.000đ");
            });
            f.Orders.Read = (_, _, _) => Task.FromResult<OrderReceipt?>(null);
            await view.Dispatcher.InvokeAsync(() => vm.RefreshCommand.ExecuteAsync(null), DispatcherPriority.Normal, token).Task.Unwrap();
            await view.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle, token);
            WpfTestHost.Run(() =>
            {
                window.UpdateLayout();
                Xunit.Assert.False(((Grid)view.FindName("OrderBody")).IsVisible);
                Xunit.Assert.Empty(vm.StatusText);
                Xunit.Assert.NotNull(vm.ErrorMessage);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(view), t => t.IsVisible && t.Text == vm.ErrorMessage);
                Xunit.Assert.Empty(errors.Messages);
            });
        }
        finally { WpfTestHost.Run(() => { window.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }); }
    }

    private static async Task WaitUntilAsync(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!predicate()) await Task.Delay(5, timeout.Token);
    }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr handle);
    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
