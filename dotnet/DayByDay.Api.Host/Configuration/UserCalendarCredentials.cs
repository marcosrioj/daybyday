using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// Calendar and Tasks access for the user a request acts for. Everyone, the owner included, uses their own encrypted
// grant, so nobody ever reaches another person's Google account.
public sealed class UserCalendarCredentials(ICurrentUser user, GoogleAccessTokens tokens)
    : IGoogleCalendarCredentials
{
    public ValueTask<string?> GetAccessToken(CancellationToken ct) => tokens.GetAccessToken(user.UserId, ct);
}
