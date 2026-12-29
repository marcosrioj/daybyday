namespace DayByDay.Models.Sms.Dtos.Sms;

// Which conversations to list, newest first. Search reads the titles, the names and the texts.
public sealed record SmsThreadQueryDto(
    string? Search = null,
    bool Unread = false,
    bool NeedsReview = false,
    Guid? ParticipantId = null,
    string? ItemKind = null,
    string? ItemId = null,
    int Offset = 0,
    int Limit = 20
);
