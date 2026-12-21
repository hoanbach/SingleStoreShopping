using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels;

// Hai Shell dùng chung vòng đời phiên và logout; từng Shell tự cung cấp ViewModel trang của mình.
public abstract class SessionShellViewModel : ObservableObject, IDisposable
{
    private readonly INavigationService _navigation;
    private readonly IDialogService _dialogs;
    private readonly IUserSession _session;
    private readonly SessionUser _user;
    private PageRoute? _currentPage;
    private int? _currentOrderId;
    private bool _logoutStarted;
    private bool _disposed;

    public AppRegion Region { get; }
    public string FullName => _user.FullName;
    public PageRoute? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public int? CurrentOrderId
    {
        get => _currentOrderId;
        private set => SetProperty(ref _currentOrderId, value);
    }

    public virtual object? CurrentPageViewModel => null;
    public IRelayCommand LogoutCommand { get; }

    protected bool CanNavigate() => CanLogout();

    protected void NavigateTo(PageRoute page)
    {
        if (CanNavigate()) _navigation.NavigateTo(page);
    }

    protected SessionShellViewModel(INavigationService navigation, IDialogService dialogs,
        IUserSession session, AppRegion region)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _user = session.CurrentUser ?? throw new InvalidOperationException("Chưa có phiên đăng nhập.");
        if (navigation.CurrentRegion != region)
            throw new InvalidOperationException("Shell không khớp vùng điều hướng hiện tại.");

        Region = region;
        _currentPage = navigation.CurrentPage;
        _currentOrderId = navigation.CurrentOrderId;
        LogoutCommand = new RelayCommand(Logout, CanLogout);
        _navigation.PropertyChanged += OnNavigationChanged;
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed) return;
        if (e.PropertyName is null or nameof(INavigationService.CurrentPage))
        {
            CurrentPage = _navigation.CurrentPage;
            OnPropertyChanged(nameof(CurrentPageViewModel));
            OnPageChanged();
        }
        if (e.PropertyName is null or nameof(INavigationService.CurrentOrderId))
        {
            CurrentOrderId = _navigation.CurrentOrderId;
            OnOrderChanged();
        }
        if (e.PropertyName is null or nameof(INavigationService.CurrentRegion))
            LogoutCommand.NotifyCanExecuteChanged();
    }

    protected virtual void OnPageChanged() { }
    protected virtual void OnOrderChanged() { }
    protected virtual void OnDisposing() { }

    private bool CanLogout() => !_disposed && !_logoutStarted &&
        _navigation.CurrentRegion == Region && ReferenceEquals(_user, _session.CurrentUser);

    private void Logout()
    {
        if (!CanLogout()) return;
        _logoutStarted = true;
        LogoutCommand.NotifyCanExecuteChanged();
        try
        {
            // Dialog phải hủy trước khi xóa phiên để kết quả modal cũ không được áp dụng.
            _dialogs.CloseOpenDialogs();
            _session.Clear();
            _navigation.ResetToLogin();
        }
        finally
        {
            if (!_disposed)
            {
                _logoutStarted = false;
                LogoutCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _navigation.PropertyChanged -= OnNavigationChanged;
        LogoutCommand.NotifyCanExecuteChanged();
        OnDisposing();
    }
}
