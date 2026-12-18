using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed class SessionsGetSessionQueryHandler(IOwnerEnvelopeStore owners, Vault vault)
    : IRequestHandler<SessionsGetSessionQuery, SessionDto>
{
    public async Task<SessionDto> Handle(SessionsGetSessionQuery query, CancellationToken ct)
    {
        var unlocked = false;
        try
        {
            vault.Authorize(query.SessionToken);
            unlocked = true;
        }
        catch (ApiErrorException error) when (error.Status == 401)
        {
            // Unauthenticated browsers still need the setup state and CSRF cookie.
        }
        return new SessionDto
        {
            Csrf = query.Csrf,
            Initialized = await owners.Exists(ct),
            Unlocked = unlocked,
            IdleMinutes = unlocked ? vault.Idle : 5,
        };
    }
}
