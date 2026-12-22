namespace DayByDay.Security.Common.Persistence.Entities;

// An account at a sign-in provider that signs one user in. Subject is the provider's stable ID of the account.
public sealed class UserIdentityEntry
{
    public required string Provider { get; init; }
    public required string Subject { get; init; }
    public Guid UserId { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
}
