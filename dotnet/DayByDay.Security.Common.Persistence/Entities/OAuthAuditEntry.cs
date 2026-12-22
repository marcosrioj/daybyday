namespace DayByDay.Security.Common.Persistence.Entities;

// What happened to a client or a connection. It holds codes, never tokens, codes or secrets.
public sealed class OAuthAuditEntry
{
    public Guid Id { get; set; }
    public DateTimeOffset TimeUtc { get; set; }
    public required string Event { get; set; }
    public string? ClientId { get; set; }
    public Guid? GrantId { get; set; }

    // Whose connection it is, when known. A client registers before anyone approves it.
    public Guid? UserId { get; set; }
    public required string Detail { get; set; }
}
