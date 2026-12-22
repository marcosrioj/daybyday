using DayByDay.Models.Security.Dtos.Integrations;

namespace DayByDay.Security.Business.Session.Integrations.Abstractions;

public interface IIntegrationService
{
    Task<IntegrationDto[]> List(CancellationToken ct);

    // Returns the provider's consent page.
    Task<string> Connect(string provider, string browser, string origin, CancellationToken ct);
    Task<bool> Disconnect(string provider, CancellationToken ct);
}
