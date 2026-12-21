using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RevokeToken;

internal sealed record RevokeTokenCommand(string Token) : IRequest<bool>;
