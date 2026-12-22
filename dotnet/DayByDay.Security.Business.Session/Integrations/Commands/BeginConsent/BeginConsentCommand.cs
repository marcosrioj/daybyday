using DayByDay.Security.Business.Session.Integrations.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;

// Returns the address of the provider's consent page.
internal sealed record BeginConsentCommand(
    string Provider,
    ConsentPurpose Purpose,
    string Browser,
    string Origin,
    string? ReturnTo
) : IRequest<string>;
