namespace DayByDay.Security.Common.Persistence.Entities;

// An authorization request that waits for a user's decision. It is deleted once decided or expired.
public sealed class OAuthRequestEntry
{
    public required string Id { get; set; }
    public required string ClientId { get; set; }
    public required string RedirectUri { get; set; }
    public required string Scopes { get; set; }
    public string? State { get; set; }
    public required string CodeChallenge { get; set; }

    // The address the client asked for, or null when it named none. The approving user's own address applies then.
    public string? Resource { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
}
