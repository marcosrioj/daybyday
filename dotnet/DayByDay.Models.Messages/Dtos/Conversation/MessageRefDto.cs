namespace DayByDay.Models.Messages.Dtos.Conversation;

// Which message, conversation or draft is meant. Id is the one here. RemoteId is the one of the mailbox, for something that
// only the mailbox has, and AccountId says which mailbox when the user has several. Exactly one of the two IDs is set.
// ThreadId takes the place of Id for an answer to the newest message of a conversation.
public sealed record MessageRefDto(
    Guid? Id = null,
    string? RemoteId = null,
    Guid? AccountId = null,
    Guid? ThreadId = null
);
