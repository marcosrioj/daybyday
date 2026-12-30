namespace DayByDay.Messages.Common.Persistence.Entities;

// A person in an email conversation, which can have several. What one of them confirms is their own. A text conversation has
// one person, who is in the conversation itself.
public sealed class MemberEntry
{
    public Guid ConversationId { get; init; }
    public Guid ParticipantId { get; init; }
    public Guid UserId { get; init; }

    // When the user last wrote to them here. Null for somebody who wrote without that, whose yes confirms nothing.
    public DateTimeOffset? ToldUtc { get; set; }
    public DateTimeOffset? ConfirmedUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
}
