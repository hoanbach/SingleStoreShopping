using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed class AdminShellViewModel : SessionShellViewModel
{
    private readonly ProductManagementViewModel? _products;
    private readonly OrderManagementViewModel? _orders;
    private readonly OrderDetailViewModel? _orderDetail;
    private readonly IOutboxDispatcher? _outboxDispatcher;
    private readonly IAdminOrderEventSubscriber? _orderEventSubscriber;
    private readonly AdminNotificationViewModel? _notifications;
    private readonly IUiDispatcher? _uiDispatcher;
    private readonly INavigationService _navigation;
    private PageRoute? _loadedPage;
    private int? _loadedOrderId;
    private bool _shellDisposed;
    public AdminNotificationViewModel? Notifications => _notifications;
    public override object? CurrentPageViewModel => CurrentPage switch
    {
        PageRoute.AdminProducts => _products,
        PageRoute.AdminOrders => _orders,
        PageRoute.AdminOrderDetail => _orderDetail,
        _ => null
    };
    public IRelayCommand DashboardCommand { get; }
    public IRelayCommand ProductsCommand { get; }
    public IRelayCommand OrdersCommand { get; }

    public AdminShellViewModel(INavigationService navigation, IDialogService dialogs, IUserSession session,
        ProductManagementViewModel products)
        : base(navigation, dialogs, session, AppRegion.AdminShell)
    {
        _navigation = navigation;
        _products = products;
        DashboardCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminDashboard), CanNavigate);
        ProductsCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminProducts), CanNavigate);
        OrdersCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminOrders), CanNavigate);
    }

    // Giữ constructor nền tảng cho các test điều hướng chưa cần dữ liệu sản phẩm.
    public AdminShellViewModel(INavigationService navigation, IDialogService dialogs, IUserSession session)
        : base(navigation, dialogs, session, AppRegion.AdminShell)
    {
        _navigation = navigation;
        DashboardCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminDashboard), CanNavigate);
        ProductsCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminProducts), CanNavigate);
        OrdersCommand = new RelayCommand(() => NavigateTo(PageRoute.AdminOrders), CanNavigate);
    }

    public AdminShellViewModel(INavigationService navigation, IDialogService dialogs, IUserSession session,
        ProductManagementViewModel products, OrderManagementViewModel orders, OrderDetailViewModel orderDetail,
        IOutboxDispatcher? outboxDispatcher = null, IAdminOrderEventSubscriber? orderEventSubscriber = null,
        AdminNotificationViewModel? notifications = null, IUiDispatcher? uiDispatcher = null)
        : this(navigation, dialogs, session, products)
    {
        _orders = orders;
        _orderDetail = orderDetail;
        _outboxDispatcher = outboxDispatcher;
        _orderEventSubscriber = orderEventSubscriber;
        _notifications = notifications;
        _uiDispatcher = uiDispatcher;
        // Đăng ký handler trước khi Start để không bỏ sót event đầu tiên; hủy đăng ký ngay đầu OnDisposing.
        if (_orderEventSubscriber is not null)
        {
            _orderEventSubscriber.EventReceived += OnOrderEventReceived;
            _orderEventSubscriber.Reconnected += OnSubscriberReconnected;
        }
        // Chỉ khởi chạy Outbox Dispatcher và Admin MQTT Subscriber trên luồng nền khi phiên Admin thực sự bắt đầu.
        _outboxDispatcher?.Start();
        _orderEventSubscriber?.Start();
        OnPageChanged();
    }

    protected override void OnDisposing()
    {
        _shellDisposed = true;
        // Hủy đăng ký sự kiện MQTT ngay đầu quá trình dispose để callback không truy cập ViewModel đã giải phóng.
        if (_orderEventSubscriber is not null)
        {
            _orderEventSubscriber.EventReceived -= OnOrderEventReceived;
            _orderEventSubscriber.Reconnected -= OnSubscriberReconnected;
        }
        _notifications?.Dispose();
        _products?.CancelPendingLoad();
        _orders?.CancelPendingLoad();
        _orderDetail?.CancelPendingLoad();
        if (_outboxDispatcher is not null)
        {
            // Dừng bất đồng bộ không khóa UI thread khi Admin đăng xuất; App.OnExit chờ dứt điểm khi tắt app.
            _ = Task.Run(async () =>
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await _outboxDispatcher.StopAsync(cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Không làm sập tiến trình khi broker đang mất kết nối lúc logout.
                }
            });
        }

        if (_orderEventSubscriber is not null)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await _orderEventSubscriber.StopAsync(cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Không làm sập tiến trình khi broker đang mất kết nối lúc logout.
                }
            });
        }
    }

    private void OnOrderEventReceived(IntegrationEventEnvelope envelope)
    {
        if (_shellDisposed)
            return;

        _notifications?.HandleEvent(envelope);

        var dispatcher = _uiDispatcher;
        if (dispatcher is null || dispatcher.IsShutdown)
            return;

        dispatcher.InvokeAsync(() =>
        {
            if (_shellDisposed)
                return;

            // MQTT chỉ là tín hiệu thông báo; luôn reload dữ liệu chính thức từ SQL Server cho màn hình đơn hàng đang mở.
            if (CurrentPage == PageRoute.AdminOrders && _orders is not null)
            {
                _ = _orders.LoadAsync();
            }
            else if (CurrentPage == PageRoute.AdminOrderDetail &&
                     _orderDetail is not null &&
                     _navigation.CurrentOrderId == envelope.AggregateId &&
                     !_orderDetail.IsUpdating)
            {
                _ = _orderDetail.LoadAsync();
            }
        });
    }

    private void OnSubscriberReconnected()
    {
        if (_shellDisposed)
            return;

        var dispatcher = _uiDispatcher;
        if (dispatcher is null || dispatcher.IsShutdown)
            return;

        dispatcher.InvokeAsync(() =>
        {
            if (_shellDisposed)
                return;

            // Sau khi reconnect, không giả định nhận đủ event lúc offline -> reload SQL nếu đang mở màn hình đơn hàng.
            if (CurrentPage == PageRoute.AdminOrders && _orders is not null)
            {
                _ = _orders.LoadAsync();
            }
            else if (CurrentPage == PageRoute.AdminOrderDetail &&
                     _orderDetail is not null &&
                     !_orderDetail.IsUpdating)
            {
                _ = _orderDetail.LoadAsync();
            }
        });
    }

    protected override void OnPageChanged()
    {
        var orderId = _navigation.CurrentOrderId;
        if (_loadedPage == CurrentPage && _loadedOrderId == orderId) return;
        _loadedPage = CurrentPage;
        _loadedOrderId = orderId;
        if (CurrentPage == PageRoute.AdminProducts && _products is not null)
            _ = _products.LoadAsync();
        else
            _products?.CancelPendingLoad();
        if (CurrentPage == PageRoute.AdminOrders && _orders is not null)
            _ = _orders.LoadAsync();
        else
            _orders?.CancelPendingLoad();
        if (CurrentPage == PageRoute.AdminOrderDetail && _orderDetail is not null)
            _ = _orderDetail.LoadAsync();
        else
            _orderDetail?.CancelPendingLoad();
    }

    protected override void OnOrderChanged() => OnPageChanged();
}
