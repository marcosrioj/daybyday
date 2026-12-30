namespace DayByDay.Messages.Common.Persistence.Entities;

// One more task, event or occurrence that the user linked to a conversation. The one with which the conversation began is
// in the conversation itself. A link holds no title: the record says it, also after somebody renamed it.
public sealed class LinkEntry
{
    public Guid UserId { get; init; }
    public Guid ConversationId { get; init; }
    public required string ItemKind { get; init; }
    public required string ItemId { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
}
