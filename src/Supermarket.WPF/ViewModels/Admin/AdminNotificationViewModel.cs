using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.ViewModels.Admin;

/// <summary>
/// Quản lý danh sách toast tạm thời (tối đa 3, tự ẩn sau 6s) và lịch sử thông báo (tối đa 50) trong phiên Admin.
/// Toàn bộ cập nhật collection đi qua IUiDispatcher; không tự chuyển trang khi Admin đang thao tác màn hình khác.
/// </summary>
public sealed class AdminNotificationViewModel : ObservableObject, IDisposable
{
    public const int MaxHistoryCount = 50;
    public const int MaxVisibleToasts = 3;
    public static readonly TimeSpan DefaultToastDuration = TimeSpan.FromSeconds(6);

    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly TimeSpan _toastDuration;
    private readonly Dictionary<Guid, CancellationTokenSource> _toastTimers = new();
    private bool _isDrawerOpen;
    private bool _disposed;

    public ObservableCollection<AdminNotificationItem> Notifications { get; } = [];
    public ObservableCollection<AdminNotificationItem> VisibleToasts { get; } = [];

    public int UnreadCount => Notifications.Count(n => !n.IsRead);
    public bool HasUnread => UnreadCount > 0;
    public bool HasNotifications => Notifications.Count > 0;
    public bool HasVisibleToasts => VisibleToasts.Count > 0;

    public bool IsDrawerOpen
    {
        get => _isDrawerOpen;
        set => SetProperty(ref _isDrawerOpen, value);
    }

    public IRelayCommand ToggleDrawerCommand { get; }
    public IRelayCommand CloseDrawerCommand { get; }
    public IRelayCommand<AdminNotificationItem> DismissToastCommand { get; }
    public IRelayCommand<AdminNotificationItem> OpenOrderCommand { get; }
    public IRelayCommand<AdminNotificationItem> MarkAsReadCommand { get; }
    public IRelayCommand MarkAllAsReadCommand { get; }
    public IRelayCommand ClearHistoryCommand { get; }

    public AdminNotificationViewModel(
        INavigationService navigation,
        IUiDispatcher uiDispatcher,
        TimeSpan? toastDuration = null)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _uiDispatcher = uiDispatcher ?? throw new ArgumentNullException(nameof(uiDispatcher));
        _toastDuration = toastDuration ?? DefaultToastDuration;
        if (_toastDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(toastDuration), "ToastDuration phải lớn hơn 0.");

        ToggleDrawerCommand = new RelayCommand(() => IsDrawerOpen = !IsDrawerOpen);
        CloseDrawerCommand = new RelayCommand(() => IsDrawerOpen = false);
        DismissToastCommand = new RelayCommand<AdminNotificationItem>(DismissToast);
        OpenOrderCommand = new RelayCommand<AdminNotificationItem>(OpenOrder);
        MarkAsReadCommand = new RelayCommand<AdminNotificationItem>(MarkAsRead);
        MarkAllAsReadCommand = new RelayCommand(MarkAllAsRead, () => HasUnread);
        ClearHistoryCommand = new RelayCommand(ClearHistory, () => HasNotifications);
    }

    /// <summary>
    /// Nhận envelope từ subscriber và đưa về UI thread qua IUiDispatcher; bỏ qua an toàn nếu đã dispose hoặc UI shutdown.
    /// </summary>
    public void HandleEvent(IntegrationEventEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (_disposed || _uiDispatcher.IsShutdown)
            return;

        var item = CreateNotificationItem(envelope);
        if (item is null)
            return;

        _uiDispatcher.InvokeAsync(() =>
        {
            if (_disposed || _uiDispatcher.IsShutdown)
                return;

            AddNotificationOnUiThread(item);
        });
    }

    private void AddNotificationOnUiThread(AdminNotificationItem item)
    {
        // Giữ tối đa 50 thông báo gần nhất trong phiên Admin.
        Notifications.Insert(0, item);
        while (Notifications.Count > MaxHistoryCount)
        {
            Notifications.RemoveAt(Notifications.Count - 1);
        }

        // Giữ tối đa 3 toast hiển thị cùng lúc.
        VisibleToasts.Insert(0, item);
        while (VisibleToasts.Count > MaxVisibleToasts)
        {
            var removed = VisibleToasts[^1];
            VisibleToasts.RemoveAt(VisibleToasts.Count - 1);
            CancelToastTimer(removed.EventId);
        }

        ScheduleToastExpiration(item);
        NotifyStateChanged();
    }

    private void ScheduleToastExpiration(AdminNotificationItem item)
    {
        CancelToastTimer(item.EventId);
        var cts = new CancellationTokenSource();
        _toastTimers[item.EventId] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_toastDuration, cts.Token).ConfigureAwait(false);
                if (_disposed || _uiDispatcher.IsShutdown)
                    return;

                _uiDispatcher.InvokeAsync(() =>
                {
                    if (!_disposed)
                        DismissToast(item);
                });
            }
            catch (OperationCanceledException)
            {
                // Toast đã bị đóng thủ công hoặc ViewModel đã dispose.
            }
        });
    }

    private void DismissToast(AdminNotificationItem? item)
    {
        if (_disposed || item is null)
            return;

        CancelToastTimer(item.EventId);
        if (VisibleToasts.Remove(item))
        {
            OnPropertyChanged(nameof(HasVisibleToasts));
        }
    }

    private void OpenOrder(AdminNotificationItem? item)
    {
        if (_disposed || item is null || item.OrderId <= 0)
            return;

        MarkAsRead(item);
        DismissToast(item);
        IsDrawerOpen = false;
        _navigation.NavigateTo(PageRoute.AdminOrderDetail, item.OrderId);
    }

    private void MarkAsRead(AdminNotificationItem? item)
    {
        if (_disposed || item is null || item.IsRead)
            return;

        item.IsRead = true;
        NotifyStateChanged();
    }

    private void MarkAllAsRead()
    {
        if (_disposed)
            return;

        var changed = false;
        foreach (var item in Notifications)
        {
            if (!item.IsRead)
            {
                item.IsRead = true;
                changed = true;
            }
        }

        if (changed)
            NotifyStateChanged();
    }

    private void ClearHistory()
    {
        if (_disposed)
            return;

        CancelAllToastTimers();
        Notifications.Clear();
        VisibleToasts.Clear();
        NotifyStateChanged();
    }

    private void NotifyStateChanged()
    {
        OnPropertyChanged(nameof(UnreadCount));
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(HasNotifications));
        OnPropertyChanged(nameof(HasVisibleToasts));
        MarkAllAsReadCommand.NotifyCanExecuteChanged();
        ClearHistoryCommand.NotifyCanExecuteChanged();
    }

    private void CancelToastTimer(Guid eventId)
    {
        if (_toastTimers.Remove(eventId, out var cts))
        {
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }
    }

    private void CancelAllToastTimers()
    {
        foreach (var cts in _toastTimers.Values)
        {
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }
        _toastTimers.Clear();
    }

    private static AdminNotificationItem? CreateNotificationItem(IntegrationEventEnvelope envelope) =>
        envelope.Data switch
        {
            OrderCreatedEvent created => new AdminNotificationItem(
                envelope.EventId,
                created.OrderId,
                envelope.EventType,
                $"Đơn hàng mới #{created.OrderId}",
                $"{created.ItemCount} sản phẩm · {created.TotalAmount.ToString("N0", ViCulture)} đ · {TranslateStatus(created.Status)}",
                envelope.OccurredAtUtc),

            OrderStatusChangedEvent changed => new AdminNotificationItem(
                envelope.EventId,
                changed.OrderId,
                envelope.EventType,
                $"Cập nhật đơn #{changed.OrderId}",
                $"Trạng thái: {TranslateStatus(changed.PreviousStatus)} → {TranslateStatus(changed.NewStatus)}",
                envelope.OccurredAtUtc),

            _ => null
        };

    private static string TranslateStatus(string status) => status switch
    {
        nameof(OrderStatus.Pending) => OrderStep.LabelFor(OrderStatus.Pending),
        nameof(OrderStatus.Confirmed) => OrderStep.LabelFor(OrderStatus.Confirmed),
        nameof(OrderStatus.Completed) => OrderStep.LabelFor(OrderStatus.Completed),
        _ => status
    };

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CancelAllToastTimers();
    }
}
