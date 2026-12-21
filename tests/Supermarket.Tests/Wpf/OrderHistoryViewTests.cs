using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Tests.Customer;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
[Xunit.Trait("Category", "Unit")]
public sealed class OrderHistoryViewTests
{
    [Xunit.Fact]
    public void SidebarResolvesHistoryAndReopensTheSelectedOrderAtBothWindowSizes()
    {
        WpfTestHost.Run(() =>
        {
            var f = new CheckoutTestContext();
            var date = new DateTime(2026, 12, 16, 10, 33, 0);
            f.Orders.ReadHistory = (_, _) => Task.FromResult<IReadOnlyList<OrderSummary>>(
            [
                new(68, date, 85000m, OrderStatus.Pending, 2),
                new(53, date.AddHours(-1), 20000m, OrderStatus.Confirmed, 1),
                new(50, date.AddDays(-1), 90000m, OrderStatus.Completed, 3)
            ]);
            f.Orders.Read = (id, _, _) => Task.FromResult<OrderReceipt?>(CheckoutTestContext.Receipt() with { OrderId = id });
            var catalog = new ObservedShoppingRepositories { DelayMilliseconds = 0 };
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            services.AddSingleton<IUserSession>(f.Session);
            services.AddSingleton<IOrderRepository>(f.Orders);
            services.AddSingleton<ICartRepository>(f.Rows);
            services.AddSingleton<IProductRepository>(catalog);
            services.AddSingleton<ICategoryRepository>(catalog);
            using var provider = services.BuildServiceProvider(validateScopes: true);
            var navigation = provider.GetRequiredService<INavigationService>();
            navigation.EnterSession();
            using var scope = provider.CreateScope();
            var shell = scope.ServiceProvider.GetRequiredService<CustomerShellViewModel>();
            var content = new ContentControl { Content = shell };
            var window = new Window
            {
                Content = content, Width = 1280, Height = 760, Left = -20000, Top = -20000,
                ShowInTaskbar = false, ShowActivated = false
            };
            var errors = new BindingErrors();
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            try
            {
                window.Show();
                window.UpdateLayout();
                var sidebar = ShoppingFilteringTests.Descendants<Button>(content).Single(button => button.Name == "HistoryButton");
                sidebar.Command.Execute(sidebar.CommandParameter);
                window.UpdateLayout();
                var history = Xunit.Assert.IsType<OrderHistoryViewModel>(shell.CurrentPageViewModel);
                var view = ShoppingFilteringTests.Descendants<OrderHistoryView>(content).Single();
                Xunit.Assert.Same(history, view.DataContext);
                var rows = (DataGrid)view.FindName("OrderRows");
                Xunit.Assert.Equal(3, rows.Items.Count);
                Xunit.Assert.Equal(68, ((OrderHistoryRow)rows.Items[0]).Summary.OrderId);
                Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(rows), text => text.Text == "85.000đ");
                Xunit.Assert.True(((StackPanel)view.FindName("FullTracking")).IsVisible);
                CaptureWindow(window, "m09-history-1280.png");

                window.Width = 900;
                window.Height = 600;
                window.UpdateLayout();
                Xunit.Assert.True(rows.ActualHeight > 0 && rows.ActualWidth > 0);
                Xunit.Assert.True(((DockPanel)view.FindName("CompactTracking")).IsVisible);
                CaptureWindow(window, "m09-history-900.png");
                var search = (TextBox)view.FindName("OrderSearchBox");
                var filter = (ListBox)view.FindName("StatusFilter");
                search.SetCurrentValue(TextBox.TextProperty, "#53");
                filter.SetCurrentValue(Selector.SelectedItemProperty,
                    history.Filters.Single(option => option.Status == OrderStatus.Confirmed));
                window.UpdateLayout();
                Xunit.Assert.Equal(53, Xunit.Assert.Single(rows.Items.Cast<OrderHistoryRow>()).Summary.OrderId);
                var open = ShoppingFilteringTests.Descendants<Button>(rows).Single(button =>
                    AutomationProperties.GetName(button) == "Xem chi tiết đơn #53");
                Xunit.Assert.True(open.IsEnabled);
                Xunit.Assert.True(open.TranslatePoint(new Point(open.ActualWidth, 0), rows).X <= rows.ActualWidth);
                open.Command.Execute(open.CommandParameter);
                window.UpdateLayout();
                Xunit.Assert.Equal(53, navigation.CurrentOrderId);
                var detail = Xunit.Assert.IsType<OrderDetailViewModel>(shell.CurrentPageViewModel);
                Xunit.Assert.Equal(53, detail.Receipt!.OrderId);
                detail.BackToHistoryCommand.Execute(null);
                window.UpdateLayout();
                Xunit.Assert.Null(navigation.CurrentOrderId);
                Xunit.Assert.Same(history, shell.CurrentPageViewModel);
                Xunit.Assert.Equal(53, Xunit.Assert.Single(history.Orders).Summary.OrderId);
                Xunit.Assert.Empty(errors.Messages);
            }
            finally
            {
                window.Close();
                PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
            }
        });
    }

    private static void CaptureWindow(Window window, string fileName)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "TestResults"));
        using var stream = File.Create(Path.Combine(folder.FullName, fileName));
        encoder.Save(stream);
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
