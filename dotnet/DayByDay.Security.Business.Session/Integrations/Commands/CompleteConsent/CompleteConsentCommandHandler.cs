using DayByDay.Security.Business.Session.Users;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;

internal sealed class CompleteConsentCommandHandler(ConsentFlow consent, ActingUser acting)
    : IRequestHandler<CompleteConsentCommand, string>
{
    public async Task<string> Handle(CompleteConsentCommand command, CancellationToken ct)
    {
        var result = await consent.Complete(
            command.Provider,
            command.Browser,
            command.Origin,
            command.State,
            command.Code,
            ct
        );
        acting.Id = result.UserId;
        return result.Destination;
    }
}
