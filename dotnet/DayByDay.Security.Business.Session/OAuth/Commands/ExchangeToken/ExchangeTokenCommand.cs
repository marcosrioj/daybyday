using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.ExchangeToken;

// Returns the token response as JSON text.
internal sealed record ExchangeTokenCommand(OAuthTokenRequestDto Request) : IRequest<string>;
