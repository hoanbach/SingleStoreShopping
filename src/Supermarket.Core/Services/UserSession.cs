using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;

namespace Supermarket.Core.Services;

public sealed class UserSession : IUserSession
{
    public SessionUser? CurrentUser { get; private set; }

    public void SetUser(SessionUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.UserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(user), "UserId phải lớn hơn 0.");

        if (string.IsNullOrWhiteSpace(user.Username))
            throw new ArgumentException("Username không được rỗng.", nameof(user));

        if (!Enum.IsDefined(user.Role))
            throw new ArgumentException("Role không hợp lệ.", nameof(user));

        if (CurrentUser is not null)
            throw new InvalidOperationException("Phải xóa phiên hiện tại trước khi đăng nhập tài khoản khác.");

        CurrentUser = user;
    }

    public void Clear() => CurrentUser = null;
}
