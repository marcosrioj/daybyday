namespace DayByDay.Models.Messages.Dtos.Sms;

// A message as it would be sent. With ThreadId it is an answer in that conversation. With ParticipantId it is a message to
// that person about the item. With neither it is the user's own reminder for the item.
public sealed record SmsPreviewRequestDto(
    string? ItemKind = null,
    string? ItemId = null,
    Guid? ParticipantId = null,
    Guid? ThreadId = null,
    string? Text = null,
    bool IncludeTitle = false
);
