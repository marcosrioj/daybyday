namespace DayByDay.Sms.Common.Persistence.Entities;

// Someone the user texts, or who wrote to the service number of the user. The same person can be a participant of two users,
// and neither learns about the other. Name is empty when the user gave none. Number is empty as well when the person was
// removed long ago, and it can be a short code or a sender name such as a company uses.
public sealed class ParticipantEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Name { get; set; }
    public required string Number { get; set; }
    public required string Digest { get; set; }
    public required string Language { get; set; }
    public DateTimeOffset? RemovedUtc { get; set; }

    // From then on nothing that this person writes is kept.
    public DateTimeOffset? BlockedUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
