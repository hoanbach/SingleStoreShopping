using System.Data;
using Microsoft.AspNetCore.Identity;
using Supermarket.Core.DTOs;
using Supermarket.Core.Interfaces;
using Supermarket.Core.Models;

namespace Supermarket.Core.Services;

public sealed class AuthService
{
    private readonly IUserRepository _users;
    private readonly IUserSession _session;
    private readonly PasswordHasher<User> _passwordHasher = new();

    public AuthService(IUserRepository users, IUserSession session)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public async Task<SessionUser?> LoginAsync(string username, string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(password);
        if (string.IsNullOrWhiteSpace(username) || username.Length > 50)
            throw new ArgumentException("Username phải có từ 1 đến 50 ký tự.", nameof(username));
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Password không được rỗng.", nameof(password));
        if (_session.CurrentUser is not null)
            throw new InvalidOperationException("Phải đăng xuất trước khi đăng nhập tài khoản khác.");

        cancellationToken.ThrowIfCancellationRequested();
        var user = await _users.GetByUsernameAsync(username, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (user is null)
            return null;
        if (!Enum.IsDefined(user.Role))
            throw new InvalidDataException("Role trong dbo.Users không hợp lệ.");
        if (string.IsNullOrWhiteSpace(user.PasswordHash))
            return null;

        PasswordVerificationResult result;
        try
        {
            result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        }
        catch (FormatException)
        {
            // Hash sai Base64 là dữ liệu xác thực không hợp lệ; không đưa hash vào lỗi trả về.
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (result is not (PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded))
            return null;

        // Seed đã dùng Identity V3; M05 chỉ xác minh, không tự ghi lại hash khi cần rehash.
        var currentUser = new SessionUser(user.UserId, user.Username, user.FullName, user.Role);
        cancellationToken.ThrowIfCancellationRequested();
        _session.SetUser(currentUser);
        return currentUser;
    }
}
