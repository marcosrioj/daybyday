using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;

internal sealed class BeginConsentCommandHandler(ConsentFlow consent, ICurrentUser user)
    : IRequestHandler<BeginConsentCommand, string>
{
    public Task<string> Handle(BeginConsentCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(
            consent.Begin(
                command.Provider,
                command.Purpose,
                command.Browser,
                command.Origin,
                command.ReturnTo,
                command.Purpose == ConsentPurpose.Connect ? user.UserId : null
            )
        );
    }
}
