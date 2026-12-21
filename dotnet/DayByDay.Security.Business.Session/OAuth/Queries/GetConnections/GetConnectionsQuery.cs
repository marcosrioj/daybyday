using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetConnections;

internal sealed record GetConnectionsQuery : IRequest<OAuthConnectionPageDto>;
