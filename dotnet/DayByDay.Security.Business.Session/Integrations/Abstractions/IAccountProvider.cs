using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Integrations.Abstractions;

public enum ConsentPurpose
{
    // Prove who the person is. No access to their data is asked for.
    SignIn,

    // Let DayByDay use the account's data.
    Connect,
}

// One trip to a provider's consent page. The state, nonce and verifier are random and used once.
public sealed record ConsentAttempt(
    ConsentPurpose Purpose,
    string Callback,
    string State,
    string Nonce,
    string Verifier
);

// The account a provider confirmed. Grant is set only when the purpose was Connect.
public sealed record ProviderAccount(string Subject, string Email, IntegrationGrant? Grant);

public sealed record ProviderToken(string Value, TimeSpan Lifetime);

// An account provider, such as Google. Signing in and connecting an account go through this interface, so supporting
// another provider means registering another implementation. Its data adapters are IPlanningProvider for tasks and
// calendars and IEmailProvider for mail, with the same Id.
public interface IAccountProvider
{
    // Short, lower case and never changed. It is stored with identities, integrations and linked records.
    string Id { get; }

    string Name { get; }

    // Whether the host has a client for this provider.
    bool Configured { get; }

    // Whether people can sign in with it, besides connecting an account.
    bool SignIn { get; }

    // What a connected account can be used for, see Capabilities.
    string[] Capabilities { get; }

    // The provider's consent page. The person returns to the attempt's callback with its state and a code.
    string Authorize(ConsentAttempt attempt);

    // Trades the code for the verified account. Throws when the provider refuses it or a required permission is missing.
    Task<ProviderAccount> Exchange(ConsentAttempt attempt, string code, CancellationToken ct);

    // A new access token. Null when the grant belongs to another client, so the user has to connect again. Throws
    // provider_reconnect when the provider no longer accepts the grant.
    Task<ProviderToken?> Refresh(IntegrationGrant grant, CancellationToken ct);
}
