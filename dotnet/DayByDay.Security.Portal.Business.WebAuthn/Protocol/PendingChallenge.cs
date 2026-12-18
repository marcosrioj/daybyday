namespace DayByDay.Security.Portal.Business.WebAuthn.Protocol;

internal sealed record PendingChallenge(DateTimeOffset ExpiresUtc, object Options);
