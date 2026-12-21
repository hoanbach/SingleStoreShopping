using Supermarket.Core.Enums;

namespace Supermarket.Core.DTOs;

// Chỉ giữ danh tính cần cho phiên; tuyệt đối không chuyển PasswordHash từ User vào đây.
public sealed record SessionUser
{
    public int UserId { get; }
    public string Username { get; }
    public string FullName { get; }
    public UserRole Role { get; }

    public SessionUser(int userId, string username, string fullName, UserRole role)
    {
        UserId = userId;
        Username = username;
        FullName = fullName;
        Role = role;
    }
}
