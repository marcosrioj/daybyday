using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Commands.RemoveAccount;
using DayByDay.Security.Business.Session.Users.Commands.RemoveUser;
using DayByDay.Security.Business.Session.Users.Commands.SetUserDisabled;
using DayByDay.Security.Business.Session.Users.Commands.SetUserRole;
using DayByDay.Security.Business.Session.Users.Queries.GetUsers;
using MediatR;

namespace DayByDay.Security.Business.Session.Users.Service;

internal sealed class UserService(ISender sender) : IUserService
{
    public async Task<UserPageDto> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Users.List");
        return await sender.Send(new GetUsersQuery(), ct);
    }

    public async Task<bool> Disable(Guid id, bool disabled, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Users.Disable");
        return await sender.Send(new SetUserDisabledCommand(id, disabled), ct);
    }

    public async Task<bool> SetRole(Guid id, string role, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Users.SetRole");
        return await sender.Send(new SetUserRoleCommand(id, role), ct);
    }

    public async Task<bool> Remove(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Users.Remove");
        return await sender.Send(new RemoveUserCommand(id), ct);
    }

    public async Task<bool> RemoveAccount(AccountRemovalRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Users.RemoveAccount");
        return await sender.Send(new RemoveAccountCommand(request), ct);
    }
}
