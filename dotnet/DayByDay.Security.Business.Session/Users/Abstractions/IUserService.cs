using DayByDay.Models.Security.Dtos.Users;

namespace DayByDay.Security.Business.Session.Users.Abstractions;

public interface IUserService
{
    Task<UserPageDto> List(CancellationToken ct);
    Task<bool> Disable(Guid id, bool disabled, CancellationToken ct);
    Task<bool> SetRole(Guid id, string role, CancellationToken ct);
    Task<bool> Remove(Guid id, CancellationToken ct);
    Task<bool> RemoveAccount(AccountRemovalRequestDto request, CancellationToken ct);
}
