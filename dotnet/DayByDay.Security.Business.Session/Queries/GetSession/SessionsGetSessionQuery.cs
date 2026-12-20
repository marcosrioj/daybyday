using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Business.Session.Queries.GetSession;

public sealed record SessionsGetSessionQuery(string Csrf, DateTimeOffset? ExpiresUtc) : IRequest<SessionDto>;
