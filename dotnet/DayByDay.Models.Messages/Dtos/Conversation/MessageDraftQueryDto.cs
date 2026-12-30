namespace DayByDay.Models.Messages.Dtos.Conversation;

// Which drafts to list, the last changed first. Mailbox asks the mailbox itself, in its own search syntax and with its own
// page token. Without it these are the drafts that DayByDay saved, by Offset.
public sealed record MessageDraftQueryDto(
    string? Channel = null,
    Guid? AccountId = null,
    int Offset = 0,
    int Limit = 20,
    bool Mailbox = false,
    string? Query = null,
    string? PageToken = null
);
