using System.ComponentModel;
using System.Windows;
using Supermarket.Core.Enums;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.Navigation;

public sealed class CheckoutDialogService : ICheckoutDialogService, IDisposable
{
    private readonly CheckoutService _checkout;
    private readonly IUserSession _session;
    private readonly INavigationService _navigation;
    private readonly Func<Window?> _owner;
    private CheckoutDialog? _open;

    public CheckoutDialogService(CheckoutService checkout, IUserSession session, INavigationService navigation, Func<Window?> owner)
    {
        _checkout = checkout; _session = session; _navigation = navigation; _owner = owner;
        _navigation.PropertyChanged += OnNavigationChanged;
    }
    public OrderReceipt? Show()
    {
        if (_open is not null) throw new InvalidOperationException("Đang có Checkout mở.");
        if (_session.CurrentUser?.Role != UserRole.Customer || _navigation.CurrentPage != PageRoute.CustomerCart)
            throw new UnauthorizedAccessException("Cần mở giỏ hàng của Customer hiện tại.");
        var owner = _owner() ?? throw new InvalidOperationException("Không có cửa sổ chính.");
        if (!owner.Dispatcher.CheckAccess()) throw new InvalidOperationException("Checkout phải mở trên UI thread.");
        var user = _session.CurrentUser;
        using var vm = new CheckoutViewModel(_checkout, _session);
        var dialog = new CheckoutDialog(vm) { Owner = owner }; _open = dialog;
        try
        {
            dialog.ShowDialog();
            return ReferenceEquals(user, _session.CurrentUser) && _navigation.CurrentRegion == AppRegion.CustomerShell ? vm.Receipt : null;
        }
        finally { _open = null; }
    }
    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_navigation.CurrentRegion != AppRegion.CustomerShell || _navigation.CurrentPage != PageRoute.CustomerCart) _open?.Close();
    }
    public void Dispose() { _navigation.PropertyChanged -= OnNavigationChanged; _open?.Close(); }
}
