namespace DayByDay.Security.Common.Persistence.Entities;

// One approval by the owner: a client may act for a user with these scopes until it is revoked.
public sealed class OAuthGrantEntry
{
    public Guid Id { get; set; }
    public required string ClientId { get; set; }
    public Guid UserId { get; set; }
    public required string Scopes { get; set; }
    public required string Resource { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? LastUsedUtc { get; set; }
    public DateTimeOffset? RevokedUtc { get; set; }
}
