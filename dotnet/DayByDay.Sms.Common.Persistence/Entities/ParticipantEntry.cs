namespace DayByDay.Sms.Common.Persistence.Entities;

// Someone the user shares appointments with. The same person can be a participant of two users, and neither learns about
// the other.
public sealed class ParticipantEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Name { get; set; }
    public required string Number { get; set; }
    public required string Digest { get; set; }
    public required string Language { get; set; }
    public DateTimeOffset? RemovedUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
