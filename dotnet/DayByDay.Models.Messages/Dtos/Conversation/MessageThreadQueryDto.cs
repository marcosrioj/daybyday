namespace DayByDay.Models.Messages.Dtos.Conversation;

// Which conversations of all channels and accounts to list, the one with the newest message first. An item finds those that
// began with it or are linked to it. Kind is guest for the ones with a person and personal for the reminders of the user.
// Search reads the titles, the names and the texts.
public sealed record MessageThreadQueryDto(
    string? Search = null,
    bool Unread = false,
    bool NeedsReview = false,
    Guid? ParticipantId = null,
    string? ItemKind = null,
    string? ItemId = null,
    int Offset = 0,
    int Limit = 20,
    string? Kind = null,
    string? Channel = null,
    Guid? AccountId = null,
    string? State = null,
    bool LinkedOnly = false
);
