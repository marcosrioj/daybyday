using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Queries.GetIntegrations;

internal sealed class GetIntegrationsQueryHandler(
    AccountProviders providers,
    IIntegrationVault vault,
    ICurrentUser user
) : IRequestHandler<GetIntegrationsQuery, IntegrationDto[]>
{
    public async Task<IntegrationDto[]> Handle(GetIntegrationsQuery query, CancellationToken ct)
    {
        var accounts = await vault.List(user.UserId, ct);
        var items = new List<IntegrationDto>();
        foreach (var provider in providers.All)
        {
            var account = accounts.FirstOrDefault(item => item.Provider == provider.Id);
            var grant = account == null ? null : await Read(provider.Id, ct);
            items.Add(
                new IntegrationDto(
                    provider.Id,
                    provider.Name,
                    provider.Configured,
                    account != null,
                    account != null && grant == null,
                    account?.Email,
                    account?.ConnectedUtc,
                    [
                        .. provider.Capabilities.Select(item => new IntegrationCapabilityDto(
                            item,
                            grant?.Allows(item) == true
                        )),
                    ]
                )
            );
        }
        return [.. items];
    }

    // A grant that cannot be opened must never prevent opening Settings, which offers to connect again.
    private async Task<IntegrationGrant?> Read(string provider, CancellationToken ct)
    {
        try
        {
            return await vault.Get(user.UserId, provider, ct);
        }
        catch (ApiErrorException)
        {
            return null;
        }
    }
}
