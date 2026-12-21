using Supermarket.Core.DTOs;

namespace Supermarket.Core.Interfaces;

public interface IUserSession
{
    SessionUser? CurrentUser { get; }

    void SetUser(SessionUser user);

    void Clear();
}
