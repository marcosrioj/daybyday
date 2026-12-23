using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;

internal sealed record CompleteConsentCommand(
    string Provider,
    string Browser,
    string Origin,
    string State,
    string Code
) : IRequest<ConsentResult>;
