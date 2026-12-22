using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Integrations.Abstractions;

// Each user's connected accounts, kept encrypted in the database.
public interface IIntegrationVault
{
    // Throws provider_reconnect when the stored grant cannot be opened.
    Task<IntegrationGrant?> Get(Guid userId, string provider, CancellationToken ct);

    // The same read for the synchronous account checks. It never calls the provider.
    IntegrationGrant? Peek(Guid userId, string provider);

    // Replaces the user's account at that provider. Throws integration_in_use when another user has connected it.
    Task Save(Guid userId, IntegrationGrant grant, CancellationToken ct);

    Task<bool> Remove(Guid userId, string provider, CancellationToken ct);

    // The user's connected accounts, without opening a grant.
    Task<ConnectedAccount[]> List(Guid userId, CancellationToken ct);

    // Every active user with a connected account, for the sync worker.
    Task<Guid[]> Users(CancellationToken ct);

    // The active users whose connected account at a provider has this address, for a mailbox notification.
    Task<Guid[]> FindByEmail(string provider, string email, CancellationToken ct);
}

public sealed record ConnectedAccount(string Provider, string Email, DateTimeOffset ConnectedUtc);
