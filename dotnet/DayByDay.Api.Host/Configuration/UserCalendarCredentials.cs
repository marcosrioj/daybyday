using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Calendar and Tasks access for the user a request acts for. The owner keeps the installation's files and a member
// uses their own encrypted grant, so nobody ever reaches another person's Google account.
public sealed class UserCalendarCredentials(
    ICurrentUser user,
    GoogleCalendarCredentials owner,
    MemberCalendarCredentials member
) : IGoogleCalendarCredentials
{
    public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
        UserRoles.IsOwner(user.UserId) ? owner.GetAccessToken(ct) : member.GetAccessToken(user.UserId, ct);
}
