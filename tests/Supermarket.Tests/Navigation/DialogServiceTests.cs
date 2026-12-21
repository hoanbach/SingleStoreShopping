using System.Windows;
using System.Windows.Threading;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.Tests.Wpf;

namespace Supermarket.Tests.Navigation;

[Xunit.Collection("WPF dispatcher")]
public sealed class DialogServiceTests
{
    [Xunit.Fact]
    public void RejectsInvalidInputAndCloseIsIdempotent()
    {
        var service = new DialogService(new UserSession(), () => null);
        Xunit.Assert.Throws<ArgumentException>(() => service.Confirm(" ", "Nội dung"));
        Xunit.Assert.Throws<ArgumentException>(() => service.Confirm("Tiêu đề", " "));
        Xunit.Assert.Throws<InvalidOperationException>(() => service.Confirm("Tiêu đề", "Nội dung"));
        service.CloseOpenDialogs();
        service.CloseOpenDialogs();
    }

    [Xunit.Fact]
    public void ConfirmationUsesOwnerAndReturnsTrueOnlyForCurrentSession()
    {
        RunSta(() =>
        {
            using var context = new DialogContext();
            context.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
            var sawOwner = false;
            var nestedRejected = false;
            context.CloseWhenOpened(dialog =>
            {
                sawOwner = ReferenceEquals(dialog.Owner, context.Owner);
                nestedRejected = Xunit.Record.Exception(() => context.Service.Confirm("Khác", "Không được mở chồng"))
                    is InvalidOperationException;
                dialog.DialogResult = true;
            });

            Xunit.Assert.True(context.Service.Confirm("Xác nhận", "Tiếp tục?"));
            Xunit.Assert.True(sawOwner);
            Xunit.Assert.True(nestedRejected);
            context.Service.CloseOpenDialogs();
        });
    }

    [Xunit.Fact]
    public void ClosingOnLogoutCancelsAndDiscardsOldResult()
    {
        RunSta(() =>
        {
            using var context = new DialogContext();
            context.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
            context.CloseWhenOpened(_ =>
            {
                context.Service.CloseOpenDialogs();
                context.Service.CloseOpenDialogs();
                context.Session.Clear();
            });

            Xunit.Assert.False(context.Service.Confirm("Xác nhận", "Tiếp tục?"));
            Xunit.Assert.Null(context.Session.CurrentUser);
        });
    }

    [Xunit.Fact]
    public void SessionChangeDuringDialogMakesConfirmedResultCancel()
    {
        RunSta(() =>
        {
            using var context = new DialogContext();
            context.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
            context.CloseWhenOpened(dialog =>
            {
                context.Session.Clear();
                context.Session.SetUser(new SessionUser(2, "customer", "Customer", UserRole.Customer));
                dialog.DialogResult = true;
            });

            Xunit.Assert.False(context.Service.Confirm("Xác nhận", "Tiếp tục?"));
        });
    }

    [Xunit.Fact]
    public void ErrorDialogCanOpenAndWrongThreadIsRejected()
    {
        RunSta(() =>
        {
            using var context = new DialogContext();
            var error = Task.Run(() => Xunit.Record.Exception(() => context.Service.Confirm("Xác nhận", "Tiếp tục?"))).Result;
            Xunit.Assert.IsType<InvalidOperationException>(error);
            context.CloseWhenOpened(dialog => dialog.Close());
            context.Service.ShowError("Lỗi", "Không thể thực hiện.");
        });
    }

    private static void RunSta(Action action) => WpfTestHost.Run(action);

    private sealed class DialogContext : IDisposable
    {
        public Window Owner { get; } = new()
        {
            Width = 1,
            Height = 1,
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None
        };

        public UserSession Session { get; } = new();
        public DialogService Service { get; }
        private DispatcherTimer? _timer;

        public DialogContext()
        {
            Owner.Show();
            Service = new DialogService(Session, () => Owner);
        }

        public void CloseWhenOpened(Action<Window> close)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            _timer.Tick += (_, _) =>
            {
                if (Owner.OwnedWindows.Count == 0) return;
                _timer.Stop();
                close(Owner.OwnedWindows[0]);
            };
            _timer.Start();
        }

        public void Dispose()
        {
            _timer?.Stop();
            Service.CloseOpenDialogs();
            Owner.Close();
        }
    }
}
