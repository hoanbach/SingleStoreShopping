using System.Collections.ObjectModel;
using System.Data.Common;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Exceptions;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Images;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class CartViewModel : ObservableObject, IDisposable
{
    private readonly CartService _cart;
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly ICheckoutDialogService? _checkout;
    private readonly SessionUser _owner;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly ShoppingImageCache _imageCache = new();
    private CancellationTokenSource? _load;
    private CancellationTokenSource? _write;
    private int _version;
    private bool _disposed;
    private bool _isBusy;
    private bool _isWriting;
    private string? _errorMessage;
    private IReadOnlyDictionary<int, BitmapSource?> _images = new Dictionary<int, BitmapSource?>();

    public ObservableCollection<CartItemViewModel> Lines { get; } = new();
    public IReadOnlyDictionary<int, BitmapSource?> Images { get => _images; private set => SetProperty(ref _images, value); }
    public string FullName => _owner.FullName;
    public decimal Total => Lines.Sum(line => line.LineTotal);
    public long ItemCount => Lines.Sum(line => (long)line.Quantity);
    public decimal PickupFee => 0m;
    public bool HasUnavailableItems => Lines.Any(line => !line.IsAvailable);
    public bool IsEmpty => !IsBusy && Lines.Count == 0 && ErrorMessage is null;
    public bool CanEditCart => IsCurrent() && !IsBusy && !IsWriting;
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) { NotifySummary(); UpdateCommands(); } }
    }
    public bool IsWriting
    {
        get => _isWriting;
        private set { if (SetProperty(ref _isWriting, value)) UpdateCommands(); }
    }
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set { if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(IsEmpty)); }
    }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand<CartItemViewModel> IncreaseCommand { get; }
    public IAsyncRelayCommand<CartItemViewModel> DecreaseCommand { get; }
    public IAsyncRelayCommand<CartItemViewModel> ApplyQuantityCommand { get; }
    public IAsyncRelayCommand<CartItemViewModel> RemoveCommand { get; }
    public IRelayCommand ContinueShoppingCommand { get; }
    public IAsyncRelayCommand CheckoutCommand { get; }

    public CartViewModel(CartService cart, INavigationService navigation, IUserSession session, ICheckoutDialogService? checkout = null)
    {
        _cart = cart;
        _navigation = navigation;
        _session = session;
        _checkout = checkout;
        _owner = session.CurrentUser ?? throw new InvalidOperationException("Cần đăng nhập để xem giỏ hàng.");
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => IsCurrent() && !IsWriting);
        IncreaseCommand = new AsyncRelayCommand<CartItemViewModel>(line => ChangeAsync(line, 1),
            line => CanWrite(line) && line!.CanEditQuantity && line.Quantity < line.Line.StockQuantity);
        DecreaseCommand = new AsyncRelayCommand<CartItemViewModel>(line => ChangeAsync(line, -1),
            line => CanWrite(line) && line!.CanEditQuantity && line.Quantity > 1 && line.Quantity - 1 <= line.Line.StockQuantity);
        ApplyQuantityCommand = new AsyncRelayCommand<CartItemViewModel>(ApplyQuantityAsync,
            line => CanWrite(line) && line!.TryGetQuantity(out var quantity) && quantity != line.Quantity);
        RemoveCommand = new AsyncRelayCommand<CartItemViewModel>(RemoveAsync, CanWrite);
        ContinueShoppingCommand = new RelayCommand(() => _navigation.NavigateTo(PageRoute.CustomerShopping), IsCurrent);
        CheckoutCommand = new AsyncRelayCommand(CheckoutAsync, () => _checkout is not null && CanEditCart &&
            Lines.Count > 0 && !HasUnavailableItems && ErrorMessage is null);
    }

    private async Task CheckoutAsync()
    {
        if (!CheckoutCommand.CanExecute(null) || _checkout is null) return;
        IsWriting = true;
        try
        {
            var receipt = _checkout.Show();
            if (!IsCurrent()) return;
            await LoadAsync();
            if (receipt is not null && IsCurrent()) _navigation.NavigateTo(PageRoute.CustomerOrderDetail, receipt.OrderId);
        }
        catch (Exception error) when (error is InvalidOperationException or UnauthorizedAccessException)
        { if (IsCurrent()) ErrorMessage = "Chưa mở được xác nhận đặt hàng. Vui lòng thử lại."; }
        finally { IsWriting = false; }
    }

    public async Task LoadAsync()
    {
        if (!IsCurrent()) return;
        _load?.Cancel();
        _load?.Dispose();
        _load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _load.Token;
        var version = ++_version;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var lines = await _cart.GetLinesAsync(token);
            var images = await _imageCache.PrepareAsync(lines.Select(line => (line.ProductId, line.ImageData)), token);
            if (version != _version || token.IsCancellationRequested || !IsCurrent()) return;
            Images = images;
            // Giữ row ViewModel và collection để không dựng lại bảng/focus mỗi lần cập nhật số lượng.
            foreach (var old in Lines.Where(old => lines.All(line => line.CartItemId != old.CartItemId)).ToArray()) Lines.Remove(old);
            for (var index = 0; index < lines.Count; index++)
            {
                var line = lines[index];
                var existing = Lines.FirstOrDefault(row => row.CartItemId == line.CartItemId);
                if (existing is null) Lines.Insert(index, new CartItemViewModel(line));
                else { existing.Update(line); if (Lines.IndexOf(existing) != index) Lines.Move(Lines.IndexOf(existing), index); }
            }
            NotifySummary();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            if (version == _version && IsCurrent()) ErrorMessage = "Không tải được giỏ hàng. Kiểm tra kết nối và thử Làm mới.";
        }
        finally { if (version == _version) IsBusy = false; }
    }

    private Task ChangeAsync(CartItemViewModel? line, int delta)
    {
        if (!CanWrite(line)) return Task.CompletedTask;
        var next = (long)line!.Quantity + delta;
        if (!line.CanEditQuantity || next < 1 || next > line.Line.StockQuantity) return Task.CompletedTask;
        return SetQuantityAsync(line, (int)next);
    }

    private Task ApplyQuantityAsync(CartItemViewModel? line)
    {
        if (!CanWrite(line) || !line!.TryGetQuantity(out var quantity) || quantity == line.Quantity) return Task.CompletedTask;
        return SetQuantityAsync(line, quantity);
    }

    private Task SetQuantityAsync(CartItemViewModel line, int quantity)
    {
        var expected = line.Quantity;
        return WriteAsync(token => _cart.SetQuantityAsync(line.CartItemId, quantity, expected, token));
    }

    private Task RemoveAsync(CartItemViewModel? line)
    {
        if (!CanWrite(line)) return Task.CompletedTask;
        var expected = line!.Quantity;
        return WriteAsync(token => _cart.RemoveAsync(line.CartItemId, expected, token));
    }

    private async Task WriteAsync(Func<CancellationToken, Task> action)
    {
        if (!CanEditCart) return;
        IsWriting = true;
        _write?.Dispose();
        _write = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _write.Token;
        ErrorMessage = null;
        try
        {
            await action(token);
            if (IsCurrent() && !token.IsCancellationRequested) await LoadAsync();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (CartUpdateException error)
        {
            if (IsCurrent() && !token.IsCancellationRequested)
            {
                await LoadAsync();
                if (ErrorMessage is null) ErrorMessage = error.Message;
            }
        }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            if (IsCurrent() && !token.IsCancellationRequested)
                ErrorMessage = "Chưa xác nhận được cập nhật giỏ hàng. Hãy Làm mới để kiểm tra dữ liệu trước khi thử lại.";
        }
        finally { IsWriting = false; }
    }

    private bool CanWrite(CartItemViewModel? line) => CanEditCart && line is not null && Lines.Contains(line);
    private bool IsCurrent() => !_disposed && ReferenceEquals(_owner, _session.CurrentUser) &&
        _navigation.CurrentRegion == AppRegion.CustomerShell && _navigation.CurrentPage == PageRoute.CustomerCart;
    private void NotifySummary()
    {
        OnPropertyChanged(nameof(Total)); OnPropertyChanged(nameof(ItemCount));
        OnPropertyChanged(nameof(IsEmpty)); OnPropertyChanged(nameof(HasUnavailableItems));
        CheckoutCommand?.NotifyCanExecuteChanged();
    }
    private void UpdateCommands()
    {
        OnPropertyChanged(nameof(CanEditCart));
        RefreshCommand?.NotifyCanExecuteChanged(); IncreaseCommand?.NotifyCanExecuteChanged();
        DecreaseCommand?.NotifyCanExecuteChanged(); RemoveCommand?.NotifyCanExecuteChanged(); ApplyQuantityCommand?.NotifyCanExecuteChanged();
        CheckoutCommand?.NotifyCanExecuteChanged();
    }
    public void CancelPendingLoad()
    {
        _load?.Cancel(); _write?.Cancel(); _version++;
        IsBusy = false; UpdateCommands();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel(); _load?.Cancel(); _write?.Cancel();
        _load?.Dispose(); _write?.Dispose(); _lifetime.Dispose();
        UpdateCommands();
    }
}
