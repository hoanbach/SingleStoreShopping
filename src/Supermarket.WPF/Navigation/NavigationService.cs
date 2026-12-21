using CommunityToolkit.Mvvm.ComponentModel;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;

namespace Supermarket.WPF.Navigation;

public sealed class NavigationService : ObservableObject, INavigationService
{
    private readonly IUserSession _session;
    private AppRegion _currentRegion = AppRegion.Login;
    private PageRoute? _currentPage;
    private int? _currentOrderId;
    private int? _activeUserId;
    private UserRole? _activeRole;

    public AppRegion CurrentRegion => _currentRegion;
    public PageRoute? CurrentPage => _currentPage;
    public int? CurrentOrderId => _currentOrderId;
    public bool CanGoBack => _currentPage is PageRoute.AdminOrderDetail or PageRoute.CustomerOrderDetail;

    public NavigationService(IUserSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public void EnterSession()
    {
        if (_currentRegion != AppRegion.Login)
            throw new InvalidOperationException("Phải trở về Login trước khi bắt đầu phiên mới.");

        var user = _session.CurrentUser ?? throw new InvalidOperationException("Chưa có phiên đăng nhập.");
        if (user.UserId <= 0 || string.IsNullOrWhiteSpace(user.Username))
            throw new InvalidOperationException("Danh tính phiên không hợp lệ.");

        var (region, page) = user.Role switch
        {
            UserRole.Admin => (AppRegion.AdminShell, PageRoute.AdminDashboard),
            UserRole.Customer => (AppRegion.CustomerShell, PageRoute.CustomerShopping),
            _ => throw new InvalidOperationException("Vai trò phiên không hợp lệ.")
        };

        _activeUserId = user.UserId;
        _activeRole = user.Role;
        SetState(region, page, null);
    }

    public void NavigateTo(PageRoute page, int? orderId = null)
    {
        EnsureActiveSession();

        var allowed = _currentRegion switch
        {
            AppRegion.AdminShell => page is PageRoute.AdminDashboard or PageRoute.AdminProducts
                or PageRoute.AdminOrders or PageRoute.AdminOrderDetail,
            AppRegion.CustomerShell => page is PageRoute.CustomerShopping or PageRoute.CustomerCart
                or PageRoute.CustomerHistory or PageRoute.CustomerOrderDetail,
            _ => false
        };
        if (!allowed)
            throw new InvalidOperationException("Trang không thuộc quyền của phiên hiện tại.");

        var isDetail = page is PageRoute.AdminOrderDetail or PageRoute.CustomerOrderDetail;
        if (isDetail ? orderId is null or <= 0 : orderId is not null)
            throw new ArgumentException("OrderId chỉ hợp lệ và bắt buộc cho trang chi tiết đơn.", nameof(orderId));

        SetState(_currentRegion, page, orderId);
    }

    public void GoBack()
    {
        EnsureActiveSession();
        var destination = _currentPage switch
        {
            PageRoute.AdminOrderDetail => PageRoute.AdminOrders,
            PageRoute.CustomerOrderDetail => PageRoute.CustomerHistory,
            _ => throw new InvalidOperationException("Trang hiện tại không có đường quay lại.")
        };
        SetState(_currentRegion, destination, null);
    }

    public void ResetToLogin()
    {
        // Logout xóa UserSession; navigation chỉ bỏ tuyến thuộc phiên cũ.
        _activeUserId = null;
        _activeRole = null;
        SetState(AppRegion.Login, null, null);
    }

    private void EnsureActiveSession()
    {
        var user = _session.CurrentUser;
        if (_currentRegion == AppRegion.Login || user is null ||
            user.UserId != _activeUserId || user.Role != _activeRole ||
            (_currentRegion == AppRegion.AdminShell && user.Role != UserRole.Admin) ||
            (_currentRegion == AppRegion.CustomerShell && user.Role != UserRole.Customer))
            throw new InvalidOperationException("Phiên điều hướng không còn hợp lệ.");
    }

    private void SetState(AppRegion region, PageRoute? page, int? orderId)
    {
        var oldCanGoBack = CanGoBack;
        var regionChanged = _currentRegion != region;
        var pageChanged = _currentPage != page;
        var orderChanged = _currentOrderId != orderId;
        _currentRegion = region;
        _currentPage = page;
        _currentOrderId = orderId;

        if (regionChanged) OnPropertyChanged(nameof(CurrentRegion));
        if (pageChanged) OnPropertyChanged(nameof(CurrentPage));
        if (orderChanged) OnPropertyChanged(nameof(CurrentOrderId));
        if (oldCanGoBack != CanGoBack) OnPropertyChanged(nameof(CanGoBack));
    }
}
