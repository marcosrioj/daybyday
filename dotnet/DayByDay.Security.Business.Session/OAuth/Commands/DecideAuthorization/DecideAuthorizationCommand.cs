using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.DecideAuthorization;

// Returns the address of the client with a code or an error.
internal sealed record DecideAuthorizationCommand(string Id, OAuthDecisionDto Decision) : IRequest<string>;
