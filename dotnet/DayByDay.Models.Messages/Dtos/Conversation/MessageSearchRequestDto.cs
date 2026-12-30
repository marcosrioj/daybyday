namespace DayByDay.Models.Messages.Dtos.Conversation;

// What to look for. Source is history for what DayByDay saved, which reads titles, names and texts, or mailbox for a live
// search in the syntax of the mail service. LabelIds, IncludeSpamTrash and PageToken belong to a mailbox, and Channel and
// Offset to the history.
public sealed record MessageSearchRequestDto(
    string Query,
    string Source = "history",
    string? Channel = null,
    Guid? AccountId = null,
    string[]? LabelIds = null,
    bool IncludeSpamTrash = false,
    string? PageToken = null,
    int Offset = 0,
    int Limit = 20
);
