using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.Tests.Customer;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using AdminDetail = Supermarket.WPF.ViewModels.Admin.OrderDetailViewModel;

namespace Supermarket.Tests.Orders;

[Xunit.Trait("Category", "Unit")]
public sealed class AdminOrderTests
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    [Xunit.Theory]
    [Xunit.InlineData(false)]
    [Xunit.InlineData(true)]
    public async Task AnonymousAndCustomerCannotListReadOrAdvance(bool customer)
    {
        var f = new AdminOrderContext();
        f.Session.Clear();
        if (customer) f.Session.SetUser(new SessionUser(2, "customer", "Khách hàng", UserRole.Customer));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetAllAsync(Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.GetByIdAsync(41, Token));
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.AdvanceStatusAsync(41, OrderStatus.Pending, Token));
        Xunit.Assert.Equal(0, f.Rows.AdminCalls);
    }

    [Xunit.Theory]
    [Xunit.InlineData(0)]
    [Xunit.InlineData(-1)]
    public async Task InvalidIdDoesNotReachRepository(int id)
    {
        var f = new AdminOrderContext();
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => f.Service.GetByIdAsync(id, Token));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => f.Service.AdvanceStatusAsync(id, OrderStatus.Pending, Token));
        Xunit.Assert.Equal(0, f.Rows.AdminCalls);
    }

    [Xunit.Theory]
    [Xunit.InlineData(0)]
    [Xunit.InlineData(99)]
    [Xunit.InlineData(3)]
    public async Task InvalidOrTerminalStatusDoesNotReachRepository(int status)
    {
        var f = new AdminOrderContext();
        if (status == (int)OrderStatus.Completed)
            await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.AdvanceStatusAsync(41, (OrderStatus)status, Token));
        else
            await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => f.Service.AdvanceStatusAsync(41, (OrderStatus)status, Token));
        Xunit.Assert.Equal(0, f.Rows.StatusWrites);
    }

    [Xunit.Fact]
    public async Task CancellationBeforeSqlAndOldSessionResultsAreRejected()
    {
        var f = new AdminOrderContext();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.GetAllAsync(canceled.Token));
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.GetByIdAsync(41, canceled.Token));
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.AdvanceStatusAsync(41, OrderStatus.Pending, canceled.Token));
        Xunit.Assert.Equal(0, f.Rows.AdminCalls);
        var delayed = new TaskCompletionSource<OrderReceipt?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rows.ReadAdminOrder = (_, _, _) => delayed.Task;
        var pending = f.Service.GetByIdAsync(41, Token);
        f.Session.Clear();
        f.Session.SetUser(new SessionUser(9, "adminB", "Admin B", UserRole.Admin));
        delayed.SetResult(f.Receipt);
        await Xunit.Assert.ThrowsAsync<UnauthorizedAccessException>(() => pending);
    }

    [Xunit.Fact]
    public async Task FiltersCombineNameCodeAndStatusAndKeepTheSameOptionsAfterReload()
    {
        var f = new AdminOrderContext();
        f.Navigation.NavigateTo(PageRoute.AdminOrders);
        var date = new DateTime(2026, 12, 19);
        f.Rows.ReadAdminOrders = (_, _) => Task.FromResult<IReadOnlyList<OrderSummary>>(
        [
            new(41, date, 30000m, OrderStatus.Pending, 1) { CustomerName = "Nguyễn Hà" },
            new(42, date, 10000m, OrderStatus.Confirmed, 1) { CustomerName = "Vũ Anh" }
        ]);
        using var vm = new OrderManagementViewModel(f.Service, f.Navigation, f.Session);
        var filters = vm.Filters;
        await vm.LoadAsync();
        Xunit.Assert.Equal(2, vm.TotalCount);
        Xunit.Assert.Equal(new[] { 2, 1, 1, 0 }, filters.Select(filter => filter.Count));
        vm.SearchText = "nguyen ha";
        var first = Xunit.Assert.Single(vm.Orders);
        Xunit.Assert.Equal(41, first.Summary.OrderId);
        vm.SelectedFilter = filters.Single(filter => filter.Status == OrderStatus.Confirmed);
        Xunit.Assert.Empty(vm.Orders);
        Xunit.Assert.False(vm.OpenOrderCommand.CanExecute(first));
        vm.SearchText = "#42";
        var second = Xunit.Assert.Single(vm.Orders);
        await vm.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Same(filters, vm.Filters);
        Xunit.Assert.Same(filters[2], vm.SelectedFilter);
        Xunit.Assert.Single(vm.Orders);
        Xunit.Assert.True(vm.OpenOrderCommand.CanExecute(second));
        vm.OpenOrderCommand.Execute(vm.Orders[0]);
        Xunit.Assert.Equal(PageRoute.AdminOrderDetail, f.Navigation.CurrentPage);
        Xunit.Assert.Equal(42, f.Navigation.CurrentOrderId);
    }

    [Xunit.Fact]
    public async Task ConfirmationCanCancelAndEverySuccessfulStepReloadsTheActualState()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        f.Dialogs.Result = false;
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(0, f.Rows.StatusWrites);
        f.Dialogs.Result = true;
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(OrderStatus.Confirmed, vm.Receipt!.Status);
        Xunit.Assert.True(vm.CanAdvance);
        Xunit.Assert.Contains("giao hàng", vm.AdvanceButtonText);
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Contains("thanh toán mô phỏng đã ghi nhận", f.Dialogs.Message);
        Xunit.Assert.Equal(OrderStatus.Completed, vm.Receipt!.Status);
        Xunit.Assert.False(vm.CanAdvance);
        Xunit.Assert.Equal(2, f.Rows.StatusWrites);
    }

    [Xunit.Fact]
    public async Task FastRepeatedClicksWriteOnceAndExposeBusyAndPropertyChanges()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rows.AdvanceStatus = (_, _, _, _) => pending.Task;
        var first = vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.True(vm.IsUpdating);
        Xunit.Assert.False(vm.AdvanceCommand.CanExecute(null));
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(1, f.Rows.StatusWrites);
        f.Receipt = f.Receipt with { Status = OrderStatus.Confirmed };
        pending.SetResult(true);
        await first.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Xunit.Assert.False(vm.IsUpdating);
        Xunit.Assert.Equal(OrderStatus.Confirmed, vm.Receipt!.Status);
        Xunit.Assert.Contains(nameof(vm.IsUpdating), names);
        Xunit.Assert.Contains(nameof(vm.Steps), names);
        Xunit.Assert.Contains(nameof(vm.CanAdvance), names);
    }

    [Xunit.Fact]
    public async Task ConcurrentUpdateReloadsTheNewStatusWithoutAutomaticallyAdvancingAgain()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        f.Rows.AdvanceStatus = (_, _, _, _) =>
        {
            f.Receipt = f.Receipt with { Status = OrderStatus.Confirmed };
            return Task.FromResult(false);
        };
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(OrderStatus.Confirmed, vm.Receipt!.Status);
        Xunit.Assert.Contains("phiên khác", vm.ErrorMessage);
        Xunit.Assert.Equal(1, f.Rows.StatusWrites);
    }

    [Xunit.Fact]
    public async Task ConflictWithFailedReloadKeepsTheConnectionErrorAndDisablesRetry()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        f.Rows.AdvanceStatus = (_, _, _, _) => Task.FromResult(false);
        f.Rows.ReadAdminOrder = (_, _, _) => Task.FromException<OrderReceipt?>(new CheckoutTestDbException());
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Null(vm.Receipt);
        Xunit.Assert.Contains("Chưa tải được chi tiết", vm.ErrorMessage);
        Xunit.Assert.False(vm.CanAdvance);
        Xunit.Assert.True(vm.RefreshCommand.CanExecute(null));
    }

    [Xunit.Fact]
    public async Task LostResponseBlocksRetryUntilSqlIsReadAgain()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        f.Rows.AdvanceStatus = (_, _, _, _) =>
        {
            f.Receipt = f.Receipt with { Status = OrderStatus.Confirmed };
            return Task.FromException<bool>(new CheckoutTestDbException());
        };
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.False(vm.CanAdvance);
        Xunit.Assert.DoesNotContain("secret", vm.ErrorMessage);
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(1, f.Rows.StatusWrites);
        await vm.RefreshCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(OrderStatus.Confirmed, vm.Receipt!.Status);
        Xunit.Assert.True(vm.CanAdvance);
    }

    [Xunit.Fact]
    public async Task LogoutCancelsPendingUpdateAndItsLateResultCannotRestoreTheOldOrder()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = CancellationToken.None;
        f.Rows.AdvanceStatus = (_, _, _, cancellation) =>
        {
            token = cancellation;
            return pending.Task;
        };
        var updating = vm.AdvanceCommand.ExecuteAsync(null);
        vm.CancelPendingLoad();
        f.Session.Clear();
        f.Navigation.ResetToLogin();
        Xunit.Assert.True(token.IsCancellationRequested);
        pending.SetResult(true);
        await updating.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Xunit.Assert.Null(vm.Receipt);
        Xunit.Assert.Empty(vm.Images);
        Xunit.Assert.Null(vm.FeedbackMessage);
        Xunit.Assert.False(vm.IsUpdating);
        Xunit.Assert.False(vm.CanAdvance);
    }

    [Xunit.Fact]
    public async Task LogoutInsideConfirmationPreventsTheWriteAndLateReadsDoNotLeakIntoAnotherRoute()
    {
        var f = new AdminOrderContext();
        using var vm = f.NewDetail();
        await vm.LoadAsync();
        f.Dialogs.OnConfirm = () => { f.Session.Clear(); f.Navigation.ResetToLogin(); return true; };
        await vm.AdvanceCommand.ExecuteAsync(null);
        Xunit.Assert.Equal(0, f.Rows.StatusWrites);
        f.Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        f.Navigation.EnterSession();
        f.Navigation.NavigateTo(PageRoute.AdminOrderDetail, 41);
        using var another = f.NewDetail();
        var delayed = new TaskCompletionSource<OrderReceipt?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Rows.ReadAdminOrder = (_, _, _) => delayed.Task;
        var reading = another.LoadAsync();
        f.Navigation.NavigateTo(PageRoute.AdminOrders);
        another.CancelPendingLoad();
        delayed.SetResult(f.Receipt);
        await reading.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Xunit.Assert.Null(another.Receipt);
        Xunit.Assert.False(another.IsBusy);
    }
}

internal sealed class AdminOrderContext
{
    public UserSession Session { get; } = new();
    public CheckoutTestOrders Rows { get; } = new();
    public AdminOrderDialogs Dialogs { get; } = new();
    public NavigationService Navigation { get; }
    public OrderService Service { get; }
    public OrderReceipt Receipt { get; set; } = CheckoutTestContext.Receipt();

    public AdminOrderContext()
    {
        Session.SetUser(new SessionUser(1, "admin", "Admin", UserRole.Admin));
        Navigation = new NavigationService(Session);
        Navigation.EnterSession();
        Service = new OrderService(Rows, Session);
        Rows.ReadAdminOrder = (_, id, _) => Task.FromResult<OrderReceipt?>(Receipt with { OrderId = id });
        Rows.AdvanceStatus = (_, _, expected, _) =>
        {
            var valid = Receipt.Status == expected;
            if (valid) Receipt = Receipt with { Status = OrderService.NextStatus(expected) };
            return Task.FromResult(valid);
        };
    }
    public AdminDetail NewDetail()
    {
        Navigation.NavigateTo(PageRoute.AdminOrderDetail, Receipt.OrderId);
        return new AdminDetail(Service, Navigation, Dialogs, Session);
    }
}

internal sealed class AdminOrderDialogs : IDialogService
{
    public bool Result { get; set; } = true;
    public string? Message { get; private set; }
    public Func<bool>? OnConfirm { get; set; }
    public bool Confirm(string title, string message) { Message = message; return OnConfirm?.Invoke() ?? Result; }
    public void ShowError(string title, string message) { }
    public void CloseOpenDialogs() { }
}
