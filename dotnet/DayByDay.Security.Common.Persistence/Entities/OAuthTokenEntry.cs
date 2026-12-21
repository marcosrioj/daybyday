namespace DayByDay.Security.Common.Persistence.Entities;

// An access or refresh token. Only its SHA-256 hash is stored. A refresh token is marked used when it is rotated.
public sealed class OAuthTokenEntry
{
    public required string TokenHash { get; set; }
    public required string Kind { get; set; }
    public Guid GrantId { get; set; }
    public required string Scopes { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset? UsedUtc { get; set; }
}
