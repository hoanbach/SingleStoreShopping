using System.ComponentModel;
using System.Windows;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.Navigation;

public sealed class ProductDetailDialogService : IProductDetailDialogService, IDisposable
{
    private readonly IUserSession _session;
    private readonly INavigationService _navigation;
    private readonly Func<Window?> _ownerProvider;
    private ProductDetailDialog? _open;

    public ProductDetailDialogService(IUserSession session, INavigationService navigation,
        Func<Window?> ownerProvider)
    {
        _session = session;
        _navigation = navigation;
        _ownerProvider = ownerProvider;
        _navigation.PropertyChanged += OnNavigationChanged;
    }

    public int? Show(ShoppingProduct product)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (_open is not null) throw new InvalidOperationException("Đã có chi tiết sản phẩm đang mở.");
        if (_navigation.CurrentRegion != AppRegion.CustomerShell || _session.CurrentUser?.Role != UserRole.Customer)
            throw new InvalidOperationException("Cần phiên Customer để xem chi tiết sản phẩm.");
        var owner = _ownerProvider() ?? throw new InvalidOperationException("Không có cửa sổ chính.");
        if (!owner.Dispatcher.CheckAccess()) throw new InvalidOperationException("Dialog phải mở trên UI thread.");
        var user = _session.CurrentUser;
        var viewModel = new ProductDetailViewModel(product);
        var dialog = new ProductDetailDialog(viewModel) { Owner = owner };
        _open = dialog;
        try
        {
            return dialog.ShowDialog() == true && ReferenceEquals(user, _session.CurrentUser) &&
                   _navigation.CurrentRegion == AppRegion.CustomerShell ? viewModel.Quantity : null;
        }
        finally { _open = null; }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((e.PropertyName is null or nameof(INavigationService.CurrentRegion)) &&
            _navigation.CurrentRegion == AppRegion.Login)
            _open?.Close();
    }

    public void Dispose()
    {
        _navigation.PropertyChanged -= OnNavigationChanged;
        _open?.Close();
    }
}
