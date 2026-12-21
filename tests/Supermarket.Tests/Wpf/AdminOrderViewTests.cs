using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Tests.Customer;
using Supermarket.Tests.Orders;
using Supermarket.WPF;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.Views.Admin;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
[Xunit.Trait("Category", "Unit")]
public sealed class AdminOrderViewTests
{
    [Xunit.Fact]
    public void ShellTemplatesAndModalConfirmationWorkAtBothSizesAndCompletedOrderIsReadOnly()
    {
        WpfTestHost.Run(() =>
        {
            var f = new AdminOrderContext();
            f.Receipt = f.Receipt with
            {
                CustomerName = "Nguyễn Hà", TotalAmount = 500000m,
                Lines = [new(1, "Cam sành", 35000m, 4), new(2, "Gạo ST25", 30000m, 6),
                    new(3, "Nước mắm truyền thống", 45000m, 2), new(4, "Xà lách xoăn", 15000m, 6)]
            };
            f.Rows.ReadAdminOrders = (_, _) => Task.FromResult<IReadOnlyList<OrderSummary>>(
            [
                new(41, f.Receipt.OrderDate, 500000m, f.Receipt.Status, 4) { CustomerName = "Nguyễn Hà" },
                new(40, f.Receipt.OrderDate, 20000m, OrderStatus.Completed, 2) { CustomerName = "Vũ Anh" }
            ]);
            Window? owner = null;
            var dialogs = new DialogService(f.Session, () => owner);
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            services.AddSingleton<IUserSession>(f.Session);
            services.AddSingleton<INavigationService>(f.Navigation);
            services.AddSingleton<IOrderRepository>(f.Rows);
            services.AddSingleton<IDialogService>(dialogs);
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            using var scope = provider.CreateScope();
            var shell = scope.ServiceProvider.GetRequiredService<AdminShellViewModel>();
            var content = new ContentControl { Content = shell };
            owner = new Window { Content = content, Width = 1280, Height = 760,
                Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
            var errors = new BindingErrors();
            PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            try
            {
                owner.Show();
                var sideButton = ShoppingFilteringTests.Descendants<Button>(content).Single(button => button.Name == "OrdersButton");
                sideButton.Command.Execute(sideButton.CommandParameter);
                owner.UpdateLayout();
                var listView = ShoppingFilteringTests.Descendants<OrderManagementView>(content).Single();
                var list = Xunit.Assert.IsType<OrderManagementViewModel>(shell.CurrentPageViewModel);
                Xunit.Assert.Same(list, listView.DataContext);
                Xunit.Assert.Equal(2, ((DataGrid)listView.FindName("AdminOrderRows")).Items.Count);
                Capture(content, "ord01-list-1280.png");
                owner.Width = 900;
                owner.Height = 600;
                owner.UpdateLayout();
                Capture(content, "ord01-list-900.png");
                var open = ShoppingFilteringTests.Descendants<Button>(listView).Single(button =>
                    AutomationProperties.GetName(button) == "Xem đơn #41");
                open.Command.Execute(open.CommandParameter);
                owner.UpdateLayout();
                var detail = Xunit.Assert.IsType<OrderDetailViewModel>(shell.CurrentPageViewModel);
                var detailView = ShoppingFilteringTests.Descendants<OrderDetailView>(content).Single();
                Xunit.Assert.Same(detail, detailView.DataContext);
                var advance = (Button)detailView.FindName("AdvanceOrderButton");
                Xunit.Assert.True(advance.IsEnabled);
                ConfirmStep(false);
                Xunit.Assert.Equal(0, f.Rows.StatusWrites);
                ConfirmStep(true);
                Xunit.Assert.Equal(OrderStatus.Confirmed, detail.Receipt!.Status);
                foreach (var (width, height) in new[] { (1280, 760), (900, 600) })
                {
                    owner.Width = width;
                    owner.Height = height;
                    owner.UpdateLayout();
                    Xunit.Assert.True(((Border)detailView.FindName("AdminOrderTotal")).IsVisible);
                    Xunit.Assert.Contains(ShoppingFilteringTests.Descendants<TextBlock>(detailView), text => text.Text == "500.000đ");
                    Capture(content, $"ord01-detail-{width}.png");
                }
                ConfirmStep(true);
                Xunit.Assert.Equal(OrderStatus.Completed, detail.Receipt!.Status);
                owner.UpdateLayout();
                Xunit.Assert.False(advance.IsEnabled);
                f.Navigation.NavigateTo(PageRoute.AdminOrderDetail, 40);
                owner.UpdateLayout();
                Xunit.Assert.Same(detail, shell.CurrentPageViewModel);
                Xunit.Assert.Equal(40, detail.Receipt!.OrderId);
                detail.BackCommand.Execute(null);
                owner.UpdateLayout();
                Xunit.Assert.Same(list, shell.CurrentPageViewModel);
                Xunit.Assert.Equal(OrderStatus.Completed, list.Orders.Single(row => row.Summary.OrderId == 41).Summary.Status);
                Xunit.Assert.Equal(2, f.Rows.StatusWrites);
                Xunit.Assert.Empty(errors.Messages);

                void ConfirmStep(bool accept)
                {
                    Exception? failure = null;
                    owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        var dialog = Application.Current.Windows.OfType<ConfirmationDialog>().Single();
                        try
                        {
                            Xunit.Assert.Same(owner, dialog.Owner);
                            var button = ShoppingFilteringTests.Descendants<Button>(dialog)
                                .Single(candidate => accept ? candidate.IsDefault : candidate.IsCancel);
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        catch (Exception error) { failure = error; dialog.Close(); }
                    }));
                    var operation = detail.AdvanceCommand.ExecuteAsync(null);
                    Xunit.Assert.True(operation.IsCompletedSuccessfully);
                    if (failure is not null) throw failure;
                }
            }
            finally
            {
                dialogs.CloseOpenDialogs();
                owner.Close();
                PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
            }
        });
    }

    private static void Capture(FrameworkElement element, string name)
    {
        // DataGrid tính lại cột sao ở lượt dispatcher sau khi đo bố cục.
        var frame = new DispatcherFrame();
        element.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "TestResults"));
        using var stream = File.Create(Path.Combine(folder.FullName, name));
        encoder.Save(stream);
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
}
