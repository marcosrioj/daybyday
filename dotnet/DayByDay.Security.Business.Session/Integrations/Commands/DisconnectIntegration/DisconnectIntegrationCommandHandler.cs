using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.DisconnectIntegration;

// Forgets the user's grant. The records already in DayByDay stay.
internal sealed class DisconnectIntegrationCommandHandler(
    AccountProviders providers,
    ConsentAttempts attempts,
    IIntegrationVault vault,
    ICurrentUser user
) : IRequestHandler<DisconnectIntegrationCommand, bool>
{
    public async Task<bool> Handle(DisconnectIntegrationCommand command, CancellationToken ct)
    {
        var provider = providers.Find(command.Provider)
            ?? throw new ApiErrorException("provider_unknown", 404);
        attempts.Cancel(user.UserId, provider.Id);
        await vault.Remove(user.UserId, provider.Id, ct);
        return true;
    }
}
