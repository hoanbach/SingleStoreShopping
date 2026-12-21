using System.Data.Common;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Images;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class CheckoutViewModel : ObservableObject, IDisposable
{
    private readonly CheckoutService _checkout;
    private readonly IUserSession _session;
    private readonly SessionUser _owner;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ShoppingImageCache _cache = new();
    private CancellationTokenSource? _operation;
    private CheckoutQuote? _quote;
    private bool _disposed, _isBusy, _needsReview, _isUnknown;
    private string? _message;
    private OrderReceipt? _receipt;
    private IReadOnlyDictionary<int, BitmapSource?> _images = new Dictionary<int, BitmapSource?>();

    public string CustomerName => _owner.FullName;
    public IReadOnlyList<CartLine> Lines => _quote?.Lines ?? [];
    public decimal Total => _quote?.Total ?? 0;
    public long ItemCount => _quote?.ItemCount ?? 0;
    public IReadOnlyDictionary<int, BitmapSource?> Images => _images;
    public bool IsBusy { get => _isBusy; private set { if (SetProperty(ref _isBusy, value)) UpdateCommands(); } }
    public bool NeedsReview { get => _needsReview; private set { if (SetProperty(ref _needsReview, value)) UpdateCommands(); } }
    public bool IsUnknown { get => _isUnknown; private set { if (SetProperty(ref _isUnknown, value)) UpdateCommands(); } }
    public string? Message { get => _message; private set => SetProperty(ref _message, value); }
    public OrderReceipt? Receipt { get => _receipt; private set { if (SetProperty(ref _receipt, value)) { OnPropertyChanged(nameof(IsSuccessful)); UpdateCommands(); } } }
    public bool IsSuccessful => Receipt is not null;
    public bool CanConfirm => IsCurrent() && !IsBusy && !NeedsReview && !IsUnknown && Receipt is null && _quote?.CanOrder == true;
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand ConfirmCommand { get; }
    public IAsyncRelayCommand ResolveCommand { get; }
    public IRelayCommand AcknowledgeCommand { get; }

    public CheckoutViewModel(CheckoutService checkout, IUserSession session)
    {
        _checkout = checkout; _session = session;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần đăng nhập để đặt hàng.");
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => IsCurrent() && !IsBusy && !IsUnknown && !IsSuccessful);
        ConfirmCommand = new AsyncRelayCommand(ConfirmAsync, () => CanConfirm);
        ResolveCommand = new AsyncRelayCommand(ResolveAsync, () => IsCurrent() && !IsBusy && IsUnknown);
        AcknowledgeCommand = new RelayCommand(() => { NeedsReview = false; Message = "Đã xem lại dữ liệu mới. Nhấn Xác nhận đặt hàng để tiếp tục."; },
            () => IsCurrent() && !IsBusy && NeedsReview && _quote?.CanOrder == true);
    }

    public async Task LoadAsync()
    {
        if (!IsCurrent() || IsBusy || IsSuccessful) return;
        if (_checkout.HasUnresolvedCommit) { IsUnknown = true; await ResolveAsync(); return; }
        if (IsUnknown) return;
        await RunAsync(async token => { Message = null; await LoadQuoteAsync(token); });
    }

    private async Task LoadQuoteAsync(CancellationToken token)
    {
        _quote = null;
        var quote = await _checkout.GetQuoteAsync(token);
        var images = await _cache.PrepareAsync(quote.Lines.Select(l => (l.ProductId, l.ImageData)), token);
        if (!IsCurrent() || token.IsCancellationRequested) return;
        _quote = quote; _images = images;
        OnPropertyChanged(nameof(Lines)); OnPropertyChanged(nameof(Total)); OnPropertyChanged(nameof(ItemCount)); OnPropertyChanged(nameof(Images));
        if (!quote.CanOrder) Message = "Giỏ hàng trống hoặc có sản phẩm không đủ điều kiện. Quay lại giỏ để điều chỉnh.";
    }

    private Task ConfirmAsync()
    {
        if (!CanConfirm || _quote is null) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var result = await _checkout.ConfirmAsync(_quote, token);
            if (!IsCurrent()) return;
            ApplyResult(result);
            if (result.Outcome == CheckoutOutcome.ReviewRequired)
            {
                NeedsReview = true;
                await LoadQuoteAsync(token);
            }
            else if (result.Outcome is CheckoutOutcome.Failed or CheckoutOutcome.PaymentFailed)
            {
                // Không phát lại cùng yêu cầu: dữ liệu được tải mới và cần người dùng xem lại trước lần xác nhận khác.
                NeedsReview = true;
                await LoadQuoteAsync(token);
            }
        });
    }

    private Task ResolveAsync()
    {
        if (!IsCurrent() || IsBusy) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            var result = await _checkout.ResolvePendingAsync(token);
            if (!IsCurrent()) return;
            ApplyResult(result);
            if (result.Outcome == CheckoutOutcome.Failed) { NeedsReview = true; await LoadQuoteAsync(token); }
        });
    }

    private void ApplyResult(CheckoutResult result)
    {
        Message = result.Message; IsUnknown = result.Outcome == CheckoutOutcome.Unknown;
        if (result.Outcome == CheckoutOutcome.Succeeded) Receipt = result.Receipt;
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        IsBusy = true;
        _operation?.Dispose(); _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _operation.Token;
        try { await action(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (CheckoutReviewException error) { if (IsCurrent()) { NeedsReview = true; Message = error.Message; } }
        catch (Exception error) when (error is DbException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        { if (IsCurrent()) Message = "Không tải hoặc xác nhận được đơn hàng. Kiểm tra kết nối và thử lại; thông tin giỏ hàng được giữ trên SQL Server."; }
        finally { IsBusy = false; }
    }

    public void CancelPending() => _operation?.Cancel();
    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser);
    private void UpdateCommands()
    {
        OnPropertyChanged(nameof(CanConfirm)); RefreshCommand?.NotifyCanExecuteChanged(); ConfirmCommand?.NotifyCanExecuteChanged();
        ResolveCommand?.NotifyCanExecuteChanged(); AcknowledgeCommand?.NotifyCanExecuteChanged();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _lifetime.Cancel(); _operation?.Cancel(); _operation?.Dispose(); _lifetime.Dispose();
        _quote = null; _images = new Dictionary<int, BitmapSource?>();
    }
}
