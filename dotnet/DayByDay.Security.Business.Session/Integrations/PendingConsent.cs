using DayByDay.Security.Business.Session.Integrations.Abstractions;

namespace DayByDay.Security.Business.Session.Integrations;

// One attempt to sign in or to connect an account, from the address the browser is sent to until the provider sends it
// back.
public sealed class PendingConsent
{
    public required IAccountProvider Provider { get; init; }
    public required ConsentAttempt Attempt { get; init; }
    public required string Browser { get; init; }
    public required string Destination { get; init; }
    public required DateTimeOffset ExpiresUtc { get; init; }

    // Who connects an account. A sign-in has nobody yet, because it has still to learn who the person is.
    public Guid? UserId { get; init; }

    internal bool Cancelled { get; set; }
    internal ITimer? Expiry { get; set; }
}
