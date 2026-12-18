namespace DayByDay.Security.Business.WebAuthn.Protocol;

internal sealed record PendingChallenge(DateTimeOffset ExpiresUtc, object Options);
