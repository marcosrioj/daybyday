namespace DayByDay.Messages.Common.Persistence.Entities;

// Someone the user writes to, or who wrote to the user, on one channel. A person with a phone and an email address is two
// of these, because nothing proves that both are theirs. The same person can be a participant of two users, and neither
// learns about the other. Name is empty when the user gave none. Address is the phone or the email address. It is empty as
// well when the person was removed long ago, and for a text it can be a short code or a sender name such as a company uses.
public sealed class ParticipantEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Channel { get; init; }
    public required string Name { get; set; }
    public required string Address { get; set; }
    public required string Digest { get; set; }
    public required string Language { get; set; }
    public DateTimeOffset? RemovedUtc { get; set; }

    // From then on nothing that this person writes is kept.
    public DateTimeOffset? BlockedUtc { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
