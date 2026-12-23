namespace DayByDay.Security.Common.Persistence.Entities;

// One approval: a client may act for this user, at this user's address, with these scopes until it is revoked.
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

    // Whether DayByDay is the user's central memory for this assistant. Null while they have not said.
    public bool? CentralMemory { get; set; }

    // When they were last asked about it or last answered.
    public DateTimeOffset? CentralMemoryAskedUtc { get; set; }
}
