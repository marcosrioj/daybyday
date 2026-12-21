using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetAuthorizationRequest;

internal sealed record GetAuthorizationRequestQuery(string Id) : IRequest<OAuthRequestDto>;
