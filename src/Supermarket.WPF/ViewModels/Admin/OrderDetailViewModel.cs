using System.Data.Common;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Images;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.ViewModels.Admin;

public sealed class OrderDetailViewModel : ObservableObject, IDisposable
{
    private readonly OrderService _orders;
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialogs;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private readonly ShoppingImageCache _imageCache = new();
    private CancellationTokenSource? _read;
    private CancellationTokenSource? _write;
    private OrderReceipt? _receipt;
    private IReadOnlyDictionary<int, BitmapSource?> _images = new Dictionary<int, BitmapSource?>();
    private string? _errorMessage;
    private string? _feedbackMessage;
    private bool _isBusy;
    private bool _isUpdating;
    private bool _mustRefresh;
    private bool _disposed;

    public OrderReceipt? Receipt
    {
        get => _receipt;
        private set
        {
            if (!SetProperty(ref _receipt, value)) return;
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(Steps));
            OnPropertyChanged(nameof(AdvanceButtonText));
            NotifyCommands();
        }
    }
    public IReadOnlyDictionary<int, BitmapSource?> Images { get => _images; private set => SetProperty(ref _images, value); }
    public string StatusText => Receipt is null ? "" : OrderStep.LabelFor(Receipt.Status);
    public IReadOnlyList<OrderStep> Steps => Receipt is null ? [] : OrderStep.For(Receipt.Status);
    public string AdvanceButtonText => Receipt?.Status switch
    {
        OrderStatus.Pending => "Chuyển sang Đã xác nhận",
        OrderStatus.Confirmed => "Xác nhận giao hàng và hoàn tất",
        _ => "Đơn đã hoàn tất"
    };
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) NotifyCommands(); }
    }
    public bool IsUpdating
    {
        get => _isUpdating;
        private set { if (SetProperty(ref _isUpdating, value)) NotifyCommands(); }
    }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public string? FeedbackMessage { get => _feedbackMessage; private set => SetProperty(ref _feedbackMessage, value); }
    public bool CanAdvance => IsCurrent() && !IsBusy && !IsUpdating && !_mustRefresh &&
        Receipt?.Status is OrderStatus.Pending or OrderStatus.Confirmed;
    public IAsyncRelayCommand AdvanceCommand { get; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand BackCommand { get; }

    public OrderDetailViewModel(OrderService orders, INavigationService navigation, IDialogService dialogs, IUserSession session)
    {
        _orders = orders;
        _navigation = navigation;
        _dialogs = dialogs;
        _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần phiên Admin.");
        AdvanceCommand = new AsyncRelayCommand(AdvanceAsync, () => CanAdvance);
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => IsCurrent() && !IsBusy && !IsUpdating);
        BackCommand = new RelayCommand(navigation.GoBack, IsCurrent);
    }

    public async Task LoadAsync()
    {
        if (!IsCurrent() || _navigation.CurrentOrderId is not { } id) return;
        CancelRead();
        using var read = new CancellationTokenSource();
        _read = read;
        IsBusy = true;
        ErrorMessage = null;
        FeedbackMessage = null;
        Receipt = null;
        Images = new Dictionary<int, BitmapSource?>();
        try
        {
            var receipt = await _orders.GetByIdAsync(id, read.Token);
            if (!IsActiveRead(read, id)) return;
            if (receipt is null)
            {
                ErrorMessage = "Không tìm thấy đơn hàng.";
                return;
            }
            _mustRefresh = false;
            Receipt = receipt with { Lines = receipt.Lines.Select(line => line with { ImageData = null }).ToArray() };
            var pictures = receipt.Lines.Where(line => line.ImageData is { Length: > 0 })
                .Select(line => (line.ProductId, line.ImageData)).ToArray();
            if (pictures.Length == 0) return;
            var images = await _imageCache.PrepareAsync(pictures, read.Token);
            if (IsActiveRead(read, id)) Images = images;
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            if (IsActiveRead(read, id))
                ErrorMessage = "Chưa tải được chi tiết đơn. Hãy kiểm tra kết nối, quyền Admin và bấm Làm mới.";
        }
        finally
        {
            if (ReferenceEquals(_read, read))
            {
                _read = null;
                IsBusy = false;
            }
        }
    }

    private async Task AdvanceAsync()
    {
        if (!CanAdvance || Receipt is not { } receipt) return;
        using var write = new CancellationTokenSource();
        _write = write;
        IsUpdating = true;
        ErrorMessage = null;
        FeedbackMessage = null;
        try
        {
            var message = receipt.Status == OrderStatus.Pending
                ? $"Xác nhận tiếp nhận đơn #{receipt.OrderId} của {receipt.CustomerName}?"
                : $"Xác nhận đã giao đơn #{receipt.OrderId} tại quầy cho {receipt.CustomerName} và xác nhận kết quả thanh toán mô phỏng đã ghi nhận?";
            if (!_dialogs.Confirm("Cập nhật trạng thái đơn hàng", message) || !IsActiveWrite(write, receipt.OrderId)) return;

            var updated = await _orders.AdvanceStatusAsync(receipt.OrderId, receipt.Status, write.Token);
            if (!IsActiveWrite(write, receipt.OrderId)) return;
            await LoadAsync();
            if (!IsActiveWrite(write, receipt.OrderId)) return;
            if (updated)
                FeedbackMessage = $"Đã lưu trạng thái {OrderStep.LabelFor(OrderService.NextStatus(receipt.Status))}.";
            else if (Receipt is not null)
                ErrorMessage = "Đơn đã thay đổi ở phiên khác. Hãy kiểm tra trạng thái vừa tải trước khi thao tác tiếp.";
        }
        catch (OperationCanceledException) when (write.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            if (!IsActiveWrite(write, receipt.OrderId)) return;
            // UPDATE có thể đã commit trước khi mất phản hồi. Khóa thao tác tới khi đọc lại SQL.
            _mustRefresh = true;
            ErrorMessage = "Chưa xác minh được cập nhật. Hãy bấm Làm mới để kiểm tra trước khi thử lại.";
        }
        finally
        {
            if (ReferenceEquals(_write, write))
            {
                _write = null;
                IsUpdating = false;
            }
        }
    }

    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.AdminShell && _navigation.CurrentPage == PageRoute.AdminOrderDetail;
    private bool IsActiveRead(CancellationTokenSource read, int id) =>
        ReferenceEquals(_read, read) && !read.IsCancellationRequested && IsCurrent() && _navigation.CurrentOrderId == id;
    private bool IsActiveWrite(CancellationTokenSource write, int id) =>
        ReferenceEquals(_write, write) && !write.IsCancellationRequested && IsCurrent() && _navigation.CurrentOrderId == id;
    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanAdvance));
        AdvanceCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
    }
    private void CancelRead()
    {
        var read = _read;
        _read = null;
        read?.Cancel();
        IsBusy = false;
    }
    public void CancelPendingLoad()
    {
        CancelRead();
        _write?.Cancel();
        Receipt = null;
        Images = new Dictionary<int, BitmapSource?>();
        ErrorMessage = null;
        FeedbackMessage = null;
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingLoad();
    }
}
