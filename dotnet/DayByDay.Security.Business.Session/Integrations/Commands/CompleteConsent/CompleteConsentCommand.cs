using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;

// Returns the page to open next. A sign-in also leaves its user in ActingUser.
internal sealed record CompleteConsentCommand(
    string Provider,
    string Browser,
    string Origin,
    string State,
    string Code
) : IRequest<string>;
