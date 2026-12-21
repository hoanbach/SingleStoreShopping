using System.Data.Common;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Services;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Login;

public sealed class LoginViewModel : ObservableObject, IDisposable
{
    private readonly AuthService _auth;
    private readonly IUserSession _session;
    private readonly INavigationService _navigation;
    private string _username = string.Empty;
    private string? _errorMessage;
    private bool _isBusy;
    private bool _disposed;
    private int _attemptVersion;

    public string Username
    {
        get => _username;
        set
        {
            value ??= string.Empty;
            if (!SetProperty(ref _username, value)) return;
            ErrorMessage = value.Length > 50 ? "Tên đăng nhập phải có từ 1 đến 50 ký tự." : null;
            LoginCommand.NotifyCanExecuteChanged();
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value)) LoginCommand.NotifyCanExecuteChanged();
        }
    }

    // M05.4 chỉ chuyển PasswordBox.Password làm tham số; VM không giữ property mật khẩu.
    public IAsyncRelayCommand<string?> LoginCommand { get; }

    public LoginViewModel(AuthService auth, IUserSession session, INavigationService navigation)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        LoginCommand = new AsyncRelayCommand<string?>(LoginAsync, CanLogin);
    }

    private bool CanLogin(string? _) => !_disposed && !IsBusy &&
        _navigation.CurrentRegion == AppRegion.Login && _session.CurrentUser is null &&
        !string.IsNullOrWhiteSpace(Username) && Username.Length <= 50;

    private async Task LoginAsync(string? password, CancellationToken cancellationToken)
    {
        if (_disposed || IsBusy || _navigation.CurrentRegion != AppRegion.Login ||
            _session.CurrentUser is not null) return;
        if (string.IsNullOrWhiteSpace(Username) || Username.Length > 50)
        {
            ErrorMessage = "Tên đăng nhập phải có từ 1 đến 50 ký tự.";
            return;
        }
        if (string.IsNullOrWhiteSpace(password))
        {
            ErrorMessage = "Vui lòng nhập mật khẩu.";
            return;
        }

        var username = Username;
        var version = ++_attemptVersion;
        ErrorMessage = null;
        IsBusy = true;
        SessionUser? authenticatedUser = null;
        try
        {
            try
            {
                authenticatedUser = await _auth.LoginAsync(username, password, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (DbException)
            {
                if (IsCurrent(version)) ErrorMessage = "Không thể kết nối cơ sở dữ liệu. Vui lòng thử lại.";
                return;
            }
            catch (InvalidDataException)
            {
                if (IsCurrent(version)) ErrorMessage = "Dữ liệu tài khoản không hợp lệ. Vui lòng liên hệ quản trị viên.";
                return;
            }
            catch (ArgumentException)
            {
                if (IsCurrent(version)) ErrorMessage = "Cấu hình kết nối cơ sở dữ liệu không hợp lệ.";
                return;
            }
            catch (InvalidOperationException)
            {
                if (IsCurrent(version)) ErrorMessage = "Không thể kết nối cơ sở dữ liệu. Vui lòng kiểm tra cấu hình.";
                return;
            }

            if (!IsCurrent(version) || cancellationToken.IsCancellationRequested)
            {
                ClearOwnedSession(authenticatedUser);
                return;
            }
            if (authenticatedUser is null)
            {
                ErrorMessage = "Tên đăng nhập hoặc mật khẩu không đúng.";
                return;
            }

            try
            {
                _navigation.EnterSession();
            }
            catch
            {
                // MainViewModel dọn scope khi tạo Shell lỗi; VM chỉ xóa đúng phiên mình vừa tạo.
                ClearOwnedSession(authenticatedUser);
                if (!_disposed && _navigation.CurrentRegion == AppRegion.Login &&
                    _session.CurrentUser is null && _attemptVersion <= version + 1)
                    ErrorMessage = "Không thể mở giao diện. Vui lòng thử lại.";
                return;
            }
        }
        finally
        {
            if (IsCurrent(version)) IsBusy = false;
        }
    }

    private bool IsCurrent(int version) => !_disposed && version == _attemptVersion;

    private void ClearOwnedSession(SessionUser? user)
    {
        if (user is null || !ReferenceEquals(_session.CurrentUser, user)) return;
        _session.Clear();
        _navigation.ResetToLogin();
    }

    internal void ResetForLogin()
    {
        _attemptVersion++;
        LoginCommand.Cancel();
        Username = string.Empty;
        ErrorMessage = null;
        IsBusy = false;
        LoginCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed) return;
        ResetForLogin();
        _disposed = true;
        LoginCommand.NotifyCanExecuteChanged();
    }
}
