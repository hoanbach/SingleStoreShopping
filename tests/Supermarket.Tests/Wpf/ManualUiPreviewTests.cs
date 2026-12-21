using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class ManualUiPreviewTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "ManualUI")]
    public void PreviewShellAndDialogsWhenDebuggingSelectedTest()
    {
        if (!Debugger.IsAttached) return;

        WpfTestHost.RunInteractive(() =>
        {
            var previousMainWindow = Application.Current.MainWindow;
            var services = new ServiceCollection();
            App.ConfigureServices(services);
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            var session = provider.GetRequiredService<IUserSession>();
            var navigation = provider.GetRequiredService<INavigationService>();
            var dialogs = provider.GetRequiredService<IDialogService>();
            var main = provider.GetRequiredService<MainWindow>();
            var viewModel = provider.GetRequiredService<MainViewModel>();
            Application.Current.MainWindow = main;
            main.Show();

            var panel = new StackPanel { Margin = new Thickness(16) };
            var control = new Window
            {
                Title = "M04.4.D — Bộ điều khiển kiểm tra, chỉ có trong Tests",
                Width = 420,
                Height = 370,
                Content = panel,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            panel.Children.Add(new TextBlock
            {
                Text = "Chọn Admin/Customer, xem Shell trong MainWindow. Hai Sidebar chưa có ảnh logo/icon được duyệt: rê chuột lên bốn vùng nút trống để xem Tooltip sau khoảng 300 ms, dùng Tab để xem focus. Mở Dialog kiểm tra Enter/Esc, resize và DPI. Đóng cửa sổ này để kết thúc test.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
            AddButton(panel, "Mở Admin Shell", () => Enter(new SessionUser(1, "admin-preview", "Quản trị kiểm tra", UserRole.Admin)));
            AddButton(panel, "Mở Customer Shell", () => Enter(new SessionUser(2, "customer-preview", "Khách hàng kiểm tra", UserRole.Customer)));
            AddButton(panel, "Dialog xác nhận", () => dialogs.Confirm("Xác nhận", "Kiểm tra Enter, Esc và focus."));
            AddButton(panel, "Dialog thông báo", () => dialogs.ShowError("Thông báo", "Kiểm tra focus, resize và tương phản."));
            AddButton(panel, "Đăng xuất", () => viewModel.CurrentViewModel?.LogoutCommand.Execute(null));

            var frame = new DispatcherFrame();
            control.Closed += (_, _) => frame.Continue = false;
            main.Closed += (_, _) => control.Close();
            try
            {
                control.Show();
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                dialogs.CloseOpenDialogs();
                control.Close();
                main.Close();
                Application.Current.MainWindow = previousMainWindow;
            }

            void Enter(SessionUser user)
            {
                dialogs.CloseOpenDialogs();
                session.Clear();
                navigation.ResetToLogin();
                session.SetUser(user);
                navigation.EnterSession();
                main.Activate();
            }
        });
    }

    private static void AddButton(Panel panel, string label, Action action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 0, 8), MinHeight = 32 };
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }
}
