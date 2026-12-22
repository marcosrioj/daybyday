using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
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
        if (!authenticated)
        {
            return status;
        }
        // Each user sees their own Google connection and never another user's. The schedule consent is the owner's.
        var owner = UserRoles.IsOwner(user.UserId);
        try
        {
            var grant = await vault.Get(user.UserId, ct);
            return status with
            {
                Connected = grant != null,
                Email = grant?.Email,
                OccurrencesConfigured = owner && status.OccurrencesConfigured,
                OccurrencesConnected = owner && grant?.Schedule != null,
                MailConnected = grant?.AllowsMail == true,
            };
        }
        catch (ApiErrorException)
        {
            // A grant that cannot be read must never prevent opening the workspace. Settings offers to reconnect.
            return status with { Connected = false, OccurrencesConnected = false };
        }
    }
}
