namespace DayByDay.Sms.Common.Persistence.Entities;

// That one generation of a number wrote to a phone. A late reply is compared with it, so that it never reaches a later user
// of the same number. It names no user and holds only a digest of the phone.
public sealed class ContactEntry
{
    public Guid LineId { get; init; }
    public int Generation { get; init; }
    public required string Recipient { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset LastUtc { get; set; }
}
