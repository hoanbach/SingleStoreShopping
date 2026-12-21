using System.ComponentModel;
using System.Windows;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Enums;
using Supermarket.Core.Models;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.WPF.Navigation;

public sealed class CatalogDialogService : ICatalogDialogService, IDisposable
{
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly Func<Window?> _ownerProvider;
    private Window? _openDialog;

    public CatalogDialogService(INavigationService navigation, IUserSession session, Func<Window?> ownerProvider)
    {
        _navigation = navigation;
        _session = session;
        _ownerProvider = ownerProvider;
        _navigation.PropertyChanged += NavigationChanged;
    }

    public Product? ShowProductForm(ProductFormViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var dialog = new ProductFormDialog(viewModel);
        var user = _session.CurrentUser;
        var accepted = Show(dialog);
        return accepted && ReferenceEquals(user, _session.CurrentUser) &&
               _navigation.CurrentRegion == AppRegion.AdminShell ? dialog.ProductResult : null;
    }

    public void ShowCategoryManager(CategoryManagementViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        Show(new CategoryManagementDialog(viewModel));
    }

    private bool Show(Window dialog)
    {
        if (_navigation.CurrentRegion != AppRegion.AdminShell || _session.CurrentUser?.Role != UserRole.Admin)
            throw new InvalidOperationException("Chỉ có thể mở quản lý sản phẩm trong phiên Admin.");
        if (_openDialog is not null)
            throw new InvalidOperationException("Đã có dialog quản lý danh mục hoặc sản phẩm đang mở.");
        var owner = _ownerProvider() ?? throw new InvalidOperationException("Không có cửa sổ chính.");
        if (!owner.Dispatcher.CheckAccess())
            throw new InvalidOperationException("Dialog phải được mở trên UI thread.");
        dialog.Owner = owner;
        _openDialog = dialog;
        try { return dialog.ShowDialog() == true; }
        finally { _openDialog = null; }
    }

    private void NavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((e.PropertyName is null or nameof(INavigationService.CurrentRegion)) &&
            _navigation.CurrentRegion == AppRegion.Login && _openDialog is not null)
            _openDialog.Close();
    }

    public void Dispose()
    {
        _navigation.PropertyChanged -= NavigationChanged;
        _openDialog?.Close();
    }
}
