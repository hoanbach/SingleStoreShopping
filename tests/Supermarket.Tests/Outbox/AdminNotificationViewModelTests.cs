using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.Tests.Outbox;

public sealed class AdminNotificationViewModelTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 16, 0, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void HandlesOrderCreatedAndOrderStatusChangedWithoutPii()
    {
        var (nav, _, _) = CreateAdminNavigation();
        var ui = new ImmediateUiDispatcher();
        using var vm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMinutes(1));

        var created = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(42, nameof(OrderStatus.Pending), 125000m, 3, SampleUtc));
        var changed = IntegrationEventEnvelope.CreateOrderStatusChanged(
            new OrderStatusChangedEvent(42, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), SampleUtc.AddMinutes(1)));

        vm.HandleEvent(created);
        vm.HandleEvent(changed);

        Xunit.Assert.Equal(2, vm.Notifications.Count);
        Xunit.Assert.Equal(2, vm.UnreadCount);
        Xunit.Assert.True(vm.HasUnread);

        // Mới nhất đứng đầu.
        var latest = vm.Notifications[0];
        Xunit.Assert.Equal(42, latest.OrderId);
        Xunit.Assert.Contains("42", latest.Title);
        Xunit.Assert.Contains("Chờ xác nhận", latest.Message);
        Xunit.Assert.Contains("Đã xác nhận", latest.Message);

        var older = vm.Notifications[1];
        Xunit.Assert.Equal(42, older.OrderId);
        Xunit.Assert.Contains("Đơn hàng mới #42", older.Title);
        Xunit.Assert.Contains("3 sản phẩm", older.Message);

        // Không có PII.
        foreach (var item in vm.Notifications)
        {
            var combined = $"{item.Title} {item.Message}".ToLowerInvariant();
            Xunit.Assert.DoesNotContain("email", combined);
            Xunit.Assert.DoesNotContain("phone", combined);
            Xunit.Assert.DoesNotContain("customer01", combined);
        }
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void EnforcesMax50HistoryMax3ToastsUnreadBadgeMarkReadAndClear()
    {
        var (nav, _, _) = CreateAdminNavigation();
        var ui = new ImmediateUiDispatcher();
        using var vm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMinutes(1));

        for (var i = 1; i <= 55; i++)
        {
            vm.HandleEvent(IntegrationEventEnvelope.CreateOrderCreated(
                new OrderCreatedEvent(i, nameof(OrderStatus.Pending), 10000m * i, 1, SampleUtc.AddSeconds(i))));
        }

        Xunit.Assert.Equal(AdminNotificationViewModel.MaxHistoryCount, vm.Notifications.Count);
        Xunit.Assert.Equal(55, vm.Notifications[0].OrderId);
        Xunit.Assert.Equal(AdminNotificationViewModel.MaxVisibleToasts, vm.VisibleToasts.Count);
        Xunit.Assert.Equal(50, vm.UnreadCount);

        // Đánh dấu đã đọc 1 mục.
        var top = vm.Notifications[0];
        vm.MarkAsReadCommand.Execute(top);
        Xunit.Assert.True(top.IsRead);
        Xunit.Assert.Equal(49, vm.UnreadCount);

        // Đóng toast thủ công.
        vm.DismissToastCommand.Execute(top);
        Xunit.Assert.Equal(2, vm.VisibleToasts.Count);

        // Đánh dấu tất cả đã đọc.
        vm.MarkAllAsReadCommand.Execute(null);
        Xunit.Assert.Equal(0, vm.UnreadCount);
        Xunit.Assert.False(vm.HasUnread);

        // Xóa lịch sử.
        vm.ClearHistoryCommand.Execute(null);
        Xunit.Assert.Empty(vm.Notifications);
        Xunit.Assert.Empty(vm.VisibleToasts);
        Xunit.Assert.False(vm.HasNotifications);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ToastAutoExpiresAfterConfiguredDurationAsync()
    {
        var (nav, _, _) = CreateAdminNavigation();
        var ui = new ImmediateUiDispatcher();
        using var vm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMilliseconds(40));

        vm.HandleEvent(IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(7, nameof(OrderStatus.Pending), 20000m, 1, SampleUtc)));
        Xunit.Assert.Single(vm.VisibleToasts);

        await Task.Delay(150, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Empty(vm.VisibleToasts);
        // Lịch sử thông báo vẫn giữ lại sau khi toast tự ẩn.
        Xunit.Assert.Single(vm.Notifications);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void OpenOrderNavigatesToExactOrderIdMarksReadAndClosesDrawer()
    {
        var (nav, _, _) = CreateAdminNavigation();
        nav.NavigateTo(PageRoute.AdminProducts);
        var ui = new ImmediateUiDispatcher();
        using var vm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMinutes(1));

        vm.HandleEvent(IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(99, nameof(OrderStatus.Pending), 50000m, 2, SampleUtc)));
        vm.IsDrawerOpen = true;

        var item = vm.Notifications[0];
        vm.OpenOrderCommand.Execute(item);

        Xunit.Assert.Equal(PageRoute.AdminOrderDetail, nav.CurrentPage);
        Xunit.Assert.Equal(99, nav.CurrentOrderId);
        Xunit.Assert.True(item.IsRead);
        Xunit.Assert.False(vm.IsDrawerOpen);
        Xunit.Assert.Empty(vm.VisibleToasts);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void IgnoresEventsSafelyWhenUiDispatcherIsShutdown()
    {
        var (nav, _, _) = CreateAdminNavigation();
        var ui = new ImmediateUiDispatcher { IsShutdown = true };
        using var vm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMinutes(1));

        vm.HandleEvent(IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(5, nameof(OrderStatus.Pending), 10000m, 1, SampleUtc)));

        Xunit.Assert.Empty(vm.Notifications);
        Xunit.Assert.Empty(vm.VisibleToasts);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task AdminShellReloadsSqlOnlyOnRelevantOrderScreensRespectsIsUpdatingAndUnsubscribesOnDisposeAsync()
    {
        var (nav, session, dialogs) = CreateAdminNavigation();
        var ui = new ImmediateUiDispatcher();
        var orderRepo = new CountingOrderRepository();
        var orderService = new OrderService(orderRepo, session);
        var productsVm = new ProductManagementViewModel(
            new ProductService(new StubProductRepository(), session),
            new CategoryService(new StubCategoryRepository(), session),
            dialogs,
            new StubCatalogDialogService(),
            session);
        var ordersVm = new OrderManagementViewModel(orderService, nav, session);
        var detailVm = new OrderDetailViewModel(orderService, nav, dialogs, session);
        var notificationsVm = new AdminNotificationViewModel(nav, ui, TimeSpan.FromMinutes(1));
        var subscriber = new ManualAdminSubscriber();

        using var shell = new AdminShellViewModel(
            nav, dialogs, session, productsVm, ordersVm, detailVm,
            outboxDispatcher: null,
            orderEventSubscriber: subscriber,
            notifications: notificationsVm,
            uiDispatcher: ui);

        // 1. Đang ở AdminProducts -> nhận event tạo notification nhưng KHÔNG reload SQL đơn hàng và KHÔNG đổi trang.
        nav.NavigateTo(PageRoute.AdminProducts);
        var env1 = IntegrationEventEnvelope.CreateOrderCreated(new OrderCreatedEvent(55, nameof(OrderStatus.Pending), 30000m, 1, SampleUtc));
        subscriber.EmitEvent(env1);
        Xunit.Assert.Equal(PageRoute.AdminProducts, nav.CurrentPage);
        Xunit.Assert.Single(notificationsVm.Notifications);
        Xunit.Assert.Equal(0, orderRepo.ListAdminCalls);
        Xunit.Assert.Equal(0, orderRepo.FindAdminCalls);

        // 2. Đang ở AdminOrders -> nhận event và Reconnected đều gọi reload SQL.
        nav.NavigateTo(PageRoute.AdminOrders);
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        var listBefore = orderRepo.ListAdminCalls;
        subscriber.EmitEvent(IntegrationEventEnvelope.CreateOrderCreated(new OrderCreatedEvent(56, nameof(OrderStatus.Pending), 40000m, 2, SampleUtc)));
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.True(orderRepo.ListAdminCalls > listBefore);

        var listBeforeReconnect = orderRepo.ListAdminCalls;
        subscriber.EmitReconnected();
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.True(orderRepo.ListAdminCalls > listBeforeReconnect);

        // 3. Đang ở AdminOrderDetail của đơn #55 -> nhận event đúng #55 reload; event #99 khác không reload.
        nav.NavigateTo(PageRoute.AdminOrderDetail, 55);
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        var findBefore = orderRepo.FindAdminCalls;
        subscriber.EmitEvent(IntegrationEventEnvelope.CreateOrderStatusChanged(
            new OrderStatusChangedEvent(99, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), SampleUtc)));
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(findBefore, orderRepo.FindAdminCalls);

        subscriber.EmitEvent(IntegrationEventEnvelope.CreateOrderStatusChanged(
            new OrderStatusChangedEvent(55, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), SampleUtc)));
        await Task.Delay(30, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.True(orderRepo.FindAdminCalls > findBefore);

        // 4. Khi OrderDetail đang IsUpdating == true -> không reload đè trong lúc Admin đang bấm cập nhật.
        var advanceGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        orderRepo.AdvanceGate = advanceGate;
        var advanceTask = detailVm.AdvanceCommand.ExecuteAsync(null);
        await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.True(detailVm.IsUpdating);
        var findDuringUpdate = orderRepo.FindAdminCalls;
        subscriber.EmitEvent(IntegrationEventEnvelope.CreateOrderStatusChanged(
            new OrderStatusChangedEvent(55, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), SampleUtc)));
        subscriber.EmitReconnected();
        await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(findDuringUpdate, orderRepo.FindAdminCalls);
        advanceGate.SetResult(true);
        await advanceTask;

        // 5. Dispose shell -> event handler được unsubscribe ngay lập tức, callback sau dispose bị bỏ qua hoàn toàn.
        var countBeforeDispose = notificationsVm.Notifications.Count;
        shell.Dispose();
        Xunit.Assert.False(subscriber.HasSubscribers);
        subscriber.EmitEvent(IntegrationEventEnvelope.CreateOrderCreated(new OrderCreatedEvent(77, nameof(OrderStatus.Pending), 10000m, 1, SampleUtc)));
        Xunit.Assert.Equal(countBeforeDispose, notificationsVm.Notifications.Count);
    }

    private static (NavigationService Nav, UserSession Session, StubDialogService Dialogs) CreateAdminNavigation()
    {
        var session = new UserSession();
        session.SetUser(new SessionUser(1, "admin01", "Admin", UserRole.Admin));
        var nav = new NavigationService(session);
        nav.EnterSession();
        return (nav, session, new StubDialogService());
    }

    private sealed class ImmediateUiDispatcher : IUiDispatcher
    {
        public bool IsShutdown { get; set; }
        public void InvokeAsync(Action action)
        {
            if (!IsShutdown) action();
        }
    }

    private sealed class ManualAdminSubscriber : IAdminOrderEventSubscriber
    {
        public bool IsRunning { get; private set; }
        public bool IsConnected => IsRunning;
        public bool HasSubscribers => EventReceived is not null || Reconnected is not null;
        public event Action<IntegrationEventEnvelope>? EventReceived;
        public event Action? Reconnected;
        public void Start() => IsRunning = true;
        public Task StopAsync(CancellationToken ct = default) { IsRunning = false; return Task.CompletedTask; }
        public void EmitEvent(IntegrationEventEnvelope env) => EventReceived?.Invoke(env);
        public void EmitReconnected() => Reconnected?.Invoke();
    }

    private sealed class CountingOrderRepository : IOrderRepository
    {
        public int ListAdminCalls { get; private set; }
        public int FindAdminCalls { get; private set; }
        public TaskCompletionSource<bool>? AdvanceGate { get; set; }

        public Task<OrderReceipt> PlaceAsync(int userId, CheckoutQuote quote, Action<int> identityKnown, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<OrderSummary>> ListForCustomerAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrderSummary>>([]);
        public Task<IReadOnlyList<OrderSummary>> ListForAdminAsync(int adminId, CancellationToken ct = default)
        {
            ListAdminCalls++;
            return Task.FromResult<IReadOnlyList<OrderSummary>>([]);
        }
        public Task<OrderReceipt?> FindForAdminAsync(int adminId, int orderId, CancellationToken ct = default)
        {
            FindAdminCalls++;
            return Task.FromResult<OrderReceipt?>(new OrderReceipt(
                orderId, 2, "Khách", SampleUtc, 30000m, OrderStatus.Pending, "Paid",
                [new OrderReceiptLine(1, "SP", 30000m, 1)]));
        }
        public async Task<bool> AdvanceStatusAsync(int adminId, int orderId, OrderStatus expectedStatus, CancellationToken ct = default)
        {
            if (AdvanceGate is not null)
                return await AdvanceGate.Task.WaitAsync(ct);
            return true;
        }
        public Task<OrderReceipt?> FindAsync(int orderId, int userId, CancellationToken ct = default, bool includeImages = false) =>
            Task.FromResult<OrderReceipt?>(null);
    }

    private sealed class StubDialogService : IDialogService
    {
        public bool Confirm(string title, string message) => true;
        public void ShowError(string title, string message) { }
        public void CloseOpenDialogs() { }
    }

    private sealed class StubProductRepository : IProductRepository
    {
        public Task<IReadOnlyList<ProductListItem>> GetAllAsync(string? search, int? categoryId, ProductStockFilter stockFilter, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProductListItem>>([]);
        public Task<Supermarket.Core.Models.Product?> GetByIdAsync(int productId, CancellationToken ct = default) =>
            Task.FromResult<Supermarket.Core.Models.Product?>(null);
        public Task<IReadOnlyList<ShoppingProduct>> GetForShoppingAsync(string? search, int? categoryId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ShoppingProduct>>([]);
        public Task<ShoppingProduct?> GetShoppingDetailAsync(int productId, CancellationToken ct = default) =>
            Task.FromResult<ShoppingProduct?>(null);
        public Task<int> AddAsync(Supermarket.Core.Models.Product product, CancellationToken ct = default) => Task.FromResult(1);
        public Task<bool> UpdateAsync(Supermarket.Core.Models.Product product, int expectedStockQuantity, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> SetStockAsync(int productId, int expectedStockQuantity, int newQuantity, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> AdjustStockAsync(int productId, int delta, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> DiscontinueAsync(int productId, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubCategoryRepository : ICategoryRepository
    {
        public Task<IReadOnlyList<Supermarket.Core.Models.Category>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Supermarket.Core.Models.Category>>([]);
        public Task<int> AddAsync(string name, CancellationToken ct = default) => Task.FromResult(1);
        public Task<bool> RenameAsync(int categoryId, string name, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> DeleteIfUnusedAsync(int categoryId, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubCatalogDialogService : ICatalogDialogService
    {
        public Supermarket.Core.Models.Product? ShowProductForm(ProductFormViewModel viewModel) => null;
        public void ShowCategoryManager(CategoryManagementViewModel viewModel) { }
    }
}
