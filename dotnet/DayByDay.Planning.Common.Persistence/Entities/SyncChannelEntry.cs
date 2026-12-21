namespace DayByDay.Planning.Common.Persistence.Entities;

// A Google Calendar watch channel. Google echoes the secret token with each notification. Only its hash is stored,
// and a channel is never archived.
public sealed class SyncChannelEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string ResourceId { get; set; }
    public required string TokenHash { get; init; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
}
