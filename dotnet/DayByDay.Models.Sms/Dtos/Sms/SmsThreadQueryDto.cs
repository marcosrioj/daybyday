namespace DayByDay.Models.Sms.Dtos.Sms;

// Which conversations to list, newest first. An item finds those that began with it or are linked to it. Kind is guest for
// the ones with a person and personal for the reminders of the user's own phone. Search reads the titles, the names and the
// texts.
public sealed record SmsThreadQueryDto(
    string? Search = null,
    bool Unread = false,
    bool NeedsReview = false,
    Guid? ParticipantId = null,
    string? ItemKind = null,
    string? ItemId = null,
    int Offset = 0,
    int Limit = 20,
    string? Kind = null
);
