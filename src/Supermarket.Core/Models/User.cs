using Supermarket.Core.Enums;

namespace Supermarket.Core.Models;

public sealed class User
{
    public int UserId { get; set; }
    public required string Username { get; set; }
    public required string PasswordHash { get; set; }
    public required string FullName { get; set; }
    public UserRole Role { get; set; }
}
