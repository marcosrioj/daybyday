namespace DayByDay.Security.Common.Persistence.Entities;

// A single-use authorization code. Only its SHA-256 hash is stored.
public sealed class OAuthCodeEntry
{
    public required string CodeHash { get; set; }
    public Guid GrantId { get; set; }
    public required string ClientId { get; set; }
    public required string RedirectUri { get; set; }
    public required string CodeChallenge { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset? UsedUtc { get; set; }
}
