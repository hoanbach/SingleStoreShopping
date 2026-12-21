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

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class OrderDetailViewModel : ObservableObject, IDisposable
{
    private readonly CheckoutService _checkout;
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private readonly ShoppingImageCache _imageCache = new();
    private static readonly IReadOnlyDictionary<int, BitmapSource?> NoImages = new Dictionary<int, BitmapSource?>();
    private IReadOnlyDictionary<int, BitmapSource?> _images = NoImages;
    private CancellationTokenSource? _load;
    private int _version;
    private bool _disposed, _isBusy;
    private string? _errorMessage;
    private OrderReceipt? _receipt;
    public string FullName => _owner.FullName;
    public IReadOnlyDictionary<int, BitmapSource?> Images { get => _images; private set => SetProperty(ref _images, value); }
    public OrderReceipt? Receipt
    {
        get => _receipt;
        private set
        {
            if (!SetProperty(ref _receipt, value)) return;
            Steps = value is null ? [] : OrderStep.For(value.Status);
            OnPropertyChanged(nameof(Steps));
            OnPropertyChanged(nameof(StatusText));
        }
    }
    public IReadOnlyList<OrderStep> Steps { get; private set; } = [];
    public string StatusText => Steps.FirstOrDefault(step => step.IsCurrent)?.Label ?? "";
    public bool IsBusy { get => _isBusy; private set => SetProperty(ref _isBusy, value); }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand ShoppingCommand { get; }
    public IRelayCommand CartCommand { get; }
    public IRelayCommand BackToHistoryCommand { get; }
    public OrderDetailViewModel(CheckoutService checkout, INavigationService navigation, IUserSession session)
    {
        _checkout = checkout; _navigation = navigation; _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần phiên Customer.");
        RefreshCommand = new AsyncRelayCommand(LoadAsync, IsCurrent);
        ShoppingCommand = new RelayCommand(() => navigation.NavigateTo(PageRoute.CustomerShopping), IsCurrent);
        CartCommand = new RelayCommand(() => navigation.NavigateTo(PageRoute.CustomerCart), IsCurrent);
        BackToHistoryCommand = new RelayCommand(navigation.GoBack, IsCurrent);
    }
    public async Task LoadAsync()
    {
        if (!IsCurrent() || _navigation.CurrentOrderId is not { } id) return;
        CancelPendingLoad(); _load = new CancellationTokenSource(); var token = _load.Token; var version = ++_version;
        IsBusy = true; ErrorMessage = null;
        bool StillViewingOrder() => version == _version && !token.IsCancellationRequested &&
            IsCurrent() && _navigation.CurrentOrderId == id;
        try
        {
            var receipt = await _checkout.FindOrderAsync(id, token);
            if (!StillViewingOrder()) return;
            if (receipt is null)
            {
                ErrorMessage = "Không tìm thấy đơn hàng thuộc tài khoản này.";
                return;
            }

            // Hiển thị dữ liệu đơn trước, chỉ giữ thumbnail sau khi giải mã ngoài luồng giao diện.
            Receipt = receipt with { Lines = receipt.Lines.Select(line => line with { ImageData = null }).ToArray() };
            var pictures = receipt.Lines.Where(line => line.ImageData is { Length: > 0 })
                .Select(line => (line.ProductId, line.ImageData)).ToArray();
            if (pictures.Length == 0) return;
            var images = await _imageCache.PrepareAsync(pictures, token);
            if (StillViewingOrder()) Images = images;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException or UnauthorizedAccessException)
        { if (StillViewingOrder()) ErrorMessage = "Chưa tải được chi tiết đơn. Hãy kiểm tra kết nối rồi Làm mới."; }
        finally { if (version == _version) IsBusy = false; }
    }
    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.CustomerShell && _navigation.CurrentPage == PageRoute.CustomerOrderDetail;
    public void CancelPendingLoad()
    {
        _version++;
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
        IsBusy = false;
        Receipt = null;
        Images = NoImages;
    }
    public void Dispose() { if (_disposed) return; _disposed = true; CancelPendingLoad(); }
}

// Chỉ biểu diễn luồng trạng thái tuần tự đã duyệt, không suy diễn thời gian chuyển bước.
public sealed record OrderStep(OrderStatus Status, string Label, OrderStatus Current)
{
    public int Number => (int)Status;
    public bool IsCurrent => Status == Current;
    public bool IsPast => Status < Current;
    public bool IsLast => Status == OrderStatus.Completed;

    internal static string LabelFor(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Chờ xác nhận",
        OrderStatus.Confirmed => "Đã xác nhận",
        OrderStatus.Completed => "Đã hoàn tất",
        _ => ""
    };

    internal static IReadOnlyList<OrderStep> For(OrderStatus current) =>
    [
        new(OrderStatus.Pending, LabelFor(OrderStatus.Pending), current),
        new(OrderStatus.Confirmed, LabelFor(OrderStatus.Confirmed), current),
        new(OrderStatus.Completed, LabelFor(OrderStatus.Completed), current)
    ];
}
