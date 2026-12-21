using System.Data.Common;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class OrderHistoryViewModel : ObservableObject, IDisposable
{
    private static readonly OrderHistoryFilter AllStatuses = new("Tất cả", null);
    private readonly CheckoutService _checkout;
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private CancellationTokenSource? _load;
    private bool _disposed;
    private bool _isBusy;
    private string? _errorMessage;
    private string _searchText = "";
    private OrderHistoryFilter _selectedFilter = AllStatuses;
    private IReadOnlyList<OrderSummary> _allOrders = [];
    private IReadOnlyList<OrderHistoryRow> _orders = [];

    public string FullName => _owner.FullName;
    public IReadOnlyList<OrderHistoryFilter> Filters { get; } =
    [
        AllStatuses,
        new(OrderStep.LabelFor(OrderStatus.Pending), OrderStatus.Pending),
        new(OrderStep.LabelFor(OrderStatus.Confirmed), OrderStatus.Confirmed),
        new(OrderStep.LabelFor(OrderStatus.Completed), OrderStatus.Completed)
    ];

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value ?? "")) ApplyFilters(); }
    }
    public OrderHistoryFilter SelectedFilter
    {
        get => _selectedFilter;
        set { if (SetProperty(ref _selectedFilter, value ?? AllStatuses)) ApplyFilters(); }
    }
    public IReadOnlyList<OrderHistoryRow> Orders
    {
        get => _orders;
        private set => SetProperty(ref _orders, value);
    }
    public OrderHistoryRow? TrackedOrder => Orders.FirstOrDefault();
    public IReadOnlyList<OrderStep> TrackingSteps =>
        TrackedOrder is { } row ? OrderStep.For(row.Summary.Status) : [];
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(StatusMessage));
            RefreshCommand.NotifyCanExecuteChanged();
            OpenOrderCommand.NotifyCanExecuteChanged();
        }
    }
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(StatusMessage)); }
    }
    public string? StatusMessage
    {
        get
        {
            if (IsBusy) return "Đang tải đơn hàng…";
            if (ErrorMessage is not null) return ErrorMessage;
            if (Orders.Count > 0) return null;
            return _allOrders.Count == 0 ? "Bạn chưa có đơn hàng nào." : "Không tìm thấy đơn hàng phù hợp.";
        }
    }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand<OrderHistoryRow> OpenOrderCommand { get; }

    public OrderHistoryViewModel(CheckoutService checkout, INavigationService navigation, IUserSession session)
    {
        _checkout = checkout;
        _navigation = navigation;
        _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần phiên Customer.");
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => IsCurrent() && !IsBusy);
        OpenOrderCommand = new RelayCommand<OrderHistoryRow>(OpenOrder, CanOpenOrder);
    }

    public async Task LoadAsync()
    {
        if (!IsCurrent() || IsBusy) return;

        using var load = new CancellationTokenSource();
        _load = load;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var orders = await _checkout.GetOrderHistoryAsync(load.Token);
            if (!IsActiveLoad(load)) return;
            _allOrders = orders;
            ApplyFilters();
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            if (!IsActiveLoad(load)) return;
            _allOrders = [];
            ErrorMessage = "Không tải được lịch sử đơn. Hãy kiểm tra kết nối và bấm Làm mới.";
            ApplyFilters();
        }
        finally
        {
            if (ReferenceEquals(_load, load))
            {
                _load = null;
                IsBusy = false;
            }
        }
    }

    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.CustomerShell && _navigation.CurrentPage == PageRoute.CustomerHistory;

    private bool IsActiveLoad(CancellationTokenSource load) =>
        ReferenceEquals(_load, load) && !load.IsCancellationRequested && IsCurrent();

    private void ApplyFilters()
    {
        var query = SearchText.Trim().TrimStart('#').Trim();
        var status = SelectedFilter.Status;
        Orders = _allOrders
            .Where(order => (status is null || order.Status == status) &&
                order.OrderId.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal))
            .Select(order => new OrderHistoryRow(order))
            .ToArray();
        OnPropertyChanged(nameof(TrackedOrder));
        OnPropertyChanged(nameof(TrackingSteps));
        OnPropertyChanged(nameof(StatusMessage));
        OpenOrderCommand.NotifyCanExecuteChanged();
    }

    private bool CanOpenOrder(OrderHistoryRow? row) =>
        row is not null && IsCurrent() && !IsBusy && Orders.Contains(row);

    private void OpenOrder(OrderHistoryRow? row)
    {
        if (row is not null && CanOpenOrder(row))
            _navigation.NavigateTo(PageRoute.CustomerOrderDetail, row.Summary.OrderId);
    }

    public void CancelPendingLoad()
    {
        // Xóa dữ liệu đang hiển thị và bỏ lượt tải cũ trước khi trang hoặc phiên thay đổi.
        var load = _load;
        _load = null;
        load?.Cancel();
        _allOrders = [];
        ErrorMessage = null;
        ApplyFilters();
        IsBusy = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingLoad();
    }
}

public sealed record OrderHistoryFilter(string Name, OrderStatus? Status);

public sealed record OrderHistoryRow(OrderSummary Summary)
{
    public string StatusText => OrderStep.LabelFor(Summary.Status);
}
