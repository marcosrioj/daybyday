namespace DayByDay.Security.Common.Persistence.Entities;

// An authorization request that waits for the owner's decision. It is deleted once decided or expired.
public sealed class OAuthRequestEntry
{
    public required string Id { get; set; }
    public required string ClientId { get; set; }
    public required string RedirectUri { get; set; }
    public required string Scopes { get; set; }
    public string? State { get; set; }
    public required string CodeChallenge { get; set; }
    public required string Resource { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
}
