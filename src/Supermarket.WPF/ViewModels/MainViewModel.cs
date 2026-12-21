using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels.Admin;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.ViewModels.Login;

namespace Supermarket.WPF.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly INavigationService _navigation;
    private readonly IUserSession _session;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly LoginViewModel _login;
    private IServiceScope? _sessionScope;
    private SessionShellViewModel? _currentViewModel;
    private bool _disposed;

    public SessionShellViewModel? CurrentViewModel
    {
        get => _currentViewModel;
        private set
        {
            if (SetProperty(ref _currentViewModel, value))
                OnPropertyChanged(nameof(ActiveViewModel));
        }
    }

    public LoginViewModel Login => _login;
    public object ActiveViewModel => (object?)CurrentViewModel ?? Login;

    public MainViewModel(INavigationService navigation, IUserSession session, IServiceScopeFactory scopeFactory,
        LoginViewModel login)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _login = login ?? throw new ArgumentNullException(nameof(login));
        _navigation.PropertyChanged += OnNavigationChanged;
        SyncRegion();
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || (e.PropertyName is not null && e.PropertyName != nameof(INavigationService.CurrentRegion)))
            return;
        SyncRegion();
    }

    private void SyncRegion()
    {
        var region = _navigation.CurrentRegion;
        if (region == AppRegion.Login)
        {
            ReleaseSessionScope();
            _login.ResetForLogin();
            return;
        }

        if (_sessionScope is not null && CurrentViewModel?.Region == region)
            return;

        ReleaseSessionScope();
        var scope = _scopeFactory.CreateScope();
        try
        {
            SessionShellViewModel shell = region switch
            {
                AppRegion.AdminShell => scope.ServiceProvider.GetRequiredService<AdminShellViewModel>(),
                AppRegion.CustomerShell => scope.ServiceProvider.GetRequiredService<CustomerShellViewModel>(),
                _ => throw new InvalidOperationException("Vùng điều hướng không hợp lệ.")
            };
            _sessionScope = scope;
            CurrentViewModel = shell;
        }
        catch
        {
            // Không giữ scope hoặc phiên nếu Shell không thể khởi tạo sau khi đăng nhập.
            scope.Dispose();
            _session.Clear();
            _navigation.ResetToLogin();
            throw;
        }
    }

    private void ReleaseSessionScope()
    {
        CurrentViewModel = null;
        _sessionScope?.Dispose();
        _sessionScope = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _navigation.PropertyChanged -= OnNavigationChanged;
        ReleaseSessionScope();
    }
}
