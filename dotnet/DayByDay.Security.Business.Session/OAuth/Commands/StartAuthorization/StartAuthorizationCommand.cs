using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.StartAuthorization;

// Returns the address to send the browser to: the owner's approval page, or the client with an error.
internal sealed record StartAuthorizationCommand(OAuthAuthorizeRequestDto Request) : IRequest<string>;
