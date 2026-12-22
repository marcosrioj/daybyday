using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed class SessionsGetSessionQueryHandler(
    AccountProviders providers,
    IUserDirectory users,
    ICurrentUser user
) : IRequestHandler<SessionsGetSessionQuery, SessionDto>
{
    public async Task<SessionDto> Handle(SessionsGetSessionQuery query, CancellationToken ct)
    {
        SignInProviderDto[] signIn =
        [
            .. providers
                .All.Where(item => item is { Configured: true, SignIn: true })
                .Select(item => new SignInProviderDto(item.Id, item.Name)),
        ];
        // The page hides what the role cannot use. The server refuses it either way.
        var profile = query.ExpiresUtc == null ? null : await users.Find(user.UserId, ct);
        return new SessionDto(
            profile != null,
            query.Csrf,
            profile == null ? null : query.ExpiresUtc,
            profile?.Email,
            profile?.Role,
            signIn
        );
    }
}
