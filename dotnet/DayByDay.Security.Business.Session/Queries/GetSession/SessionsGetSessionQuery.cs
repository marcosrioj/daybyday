using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed class SessionsGetSessionQuery : IRequest<SessionDto>
{
    public required string? SessionToken
    {
        get; init;
    }
    public required string Csrf
    {
        get; init;
    }
}
