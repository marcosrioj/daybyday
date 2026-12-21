using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed class SessionsGetSessionQueryHandler(
    IGoogleConnection google,
    IGoogleGrantVault vault,
    ICurrentUser user
) : IRequestHandler<SessionsGetSessionQuery, SessionDto>
{
    public async Task<SessionDto> Handle(SessionsGetSessionQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var authenticated = query.ExpiresUtc.HasValue;
        var status = google.Status(query.Csrf, authenticated) with
        {
            Authenticated = authenticated,
            ExpiresUtc = query.ExpiresUtc,
        };
        if (!authenticated || UserRoles.IsOwner(user.UserId))
        {
            return status;
        }
        // A member sees their own Google connection, never the owner's.
        var grant = await vault.Get(user.UserId, ct);
        return status with
        {
            Connected = grant != null,
            Email = grant?.Email,
            OccurrencesConfigured = false,
            OccurrencesConnected = false,
            MailConnected = grant?.AllowsMail == true,
        };
    }
}
