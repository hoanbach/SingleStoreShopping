using System.Data.Common;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed class OrderManagementViewModel : ObservableObject, IDisposable
{
    private readonly OrderService _orders;
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private IReadOnlyList<OrderSummary> _allOrders = [];
    private IReadOnlyList<OrderHistoryRow> _rows = [];
    private CancellationTokenSource? _load;
    private string _searchText = "";
    private string? _errorMessage;
    private AdminOrderFilter _selectedFilter;
    private bool _isBusy;
    private bool _disposed;

    public IReadOnlyList<AdminOrderFilter> Filters { get; } =
    [
        new("Tất cả", null),
        new(OrderStep.LabelFor(OrderStatus.Pending), OrderStatus.Pending),
        new(OrderStep.LabelFor(OrderStatus.Confirmed), OrderStatus.Confirmed),
        new(OrderStep.LabelFor(OrderStatus.Completed), OrderStatus.Completed)
    ];
    public IReadOnlyList<OrderHistoryRow> Orders { get => _rows; private set => SetProperty(ref _rows, value); }
    public int TotalCount => _allOrders.Count;
    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value ?? "")) ApplyFilters(); }
    }
    public AdminOrderFilter SelectedFilter
    {
        get => _selectedFilter;
        set { if (SetProperty(ref _selectedFilter, value ?? Filters[0])) ApplyFilters(); }
    }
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
            return TotalCount == 0 ? "Chưa có đơn hàng." : "Không tìm thấy đơn hàng phù hợp.";
        }
    }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand<OrderHistoryRow> OpenOrderCommand { get; }

    public OrderManagementViewModel(OrderService orders, INavigationService navigation, IUserSession session)
    {
        _orders = orders;
        _navigation = navigation;
        _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần phiên Admin.");
        _selectedFilter = Filters[0];
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => IsCurrent() && !IsBusy);
        OpenOrderCommand = new RelayCommand<OrderHistoryRow>(OpenOrder, CanOpen);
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
            var orders = await _orders.GetAllAsync(load.Token);
            if (!IsActive(load)) return;
            _allOrders = orders;
            foreach (var filter in Filters)
                filter.Count = orders.Count(order => filter.Status is null || order.Status == filter.Status);
            ApplyFilters();
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            if (!IsActive(load)) return;
            ErrorMessage = "Không tải được đơn hàng. Hãy kiểm tra kết nối, quyền Admin và bấm Làm mới.";
            ClearRows();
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

    private void ApplyFilters()
    {
        var query = SearchText.Trim();
        var idQuery = query.TrimStart('#');
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        Orders = _allOrders.Where(order =>
                (SelectedFilter.Status is null || order.Status == SelectedFilter.Status) &&
                (order.OrderId.ToString(CultureInfo.InvariantCulture).Contains(idQuery, StringComparison.Ordinal) ||
                 compare.IndexOf(order.CustomerName ?? "", query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0))
            .Select(order => new OrderHistoryRow(order)).ToArray();
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(StatusMessage));
        OpenOrderCommand.NotifyCanExecuteChanged();
    }

    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.AdminShell && _navigation.CurrentPage == PageRoute.AdminOrders;
    private bool IsActive(CancellationTokenSource load) => ReferenceEquals(_load, load) && !load.IsCancellationRequested && IsCurrent();
    private bool CanOpen(OrderHistoryRow? row) => row is not null && IsCurrent() && !IsBusy && Orders.Contains(row);
    private void OpenOrder(OrderHistoryRow? row)
    {
        if (row is not null && CanOpen(row)) _navigation.NavigateTo(PageRoute.AdminOrderDetail, row.Summary.OrderId);
    }
    private void ClearRows()
    {
        _allOrders = [];
        foreach (var filter in Filters) filter.Count = 0;
        ApplyFilters();
    }
    public void CancelPendingLoad()
    {
        var load = _load;
        _load = null;
        load?.Cancel();
        ClearRows();
        ErrorMessage = null;
        IsBusy = false;
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingLoad();
    }
}

public sealed class AdminOrderFilter(string name, OrderStatus? status) : ObservableObject
{
    private int _count;
    public string Name { get; } = name;
    public OrderStatus? Status { get; } = status;
    public int Count { get => _count; internal set => SetProperty(ref _count, value); }
}
