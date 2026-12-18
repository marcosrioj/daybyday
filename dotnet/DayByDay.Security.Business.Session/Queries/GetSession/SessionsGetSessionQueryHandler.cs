using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed class SessionsGetSessionQueryHandler(IGoogleConnection google)
    : IRequestHandler<SessionsGetSessionQuery, SessionDto>
{
    public Task<SessionDto> Handle(SessionsGetSessionQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(google.Status(query.Csrf));
    }
}
