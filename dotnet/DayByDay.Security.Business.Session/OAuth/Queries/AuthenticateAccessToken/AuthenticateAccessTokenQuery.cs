using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.AuthenticateAccessToken;

internal sealed record AuthenticateAccessTokenQuery(string Token) : IRequest<OAuthPrincipalDto?>;
