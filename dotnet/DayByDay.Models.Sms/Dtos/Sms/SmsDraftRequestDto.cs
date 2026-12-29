namespace DayByDay.Models.Sms.Dtos.Sms;

// A message to one participant about one task or event. IncludeTitle puts the title of the item in the message.
public sealed record SmsDraftRequestDto(
    string ItemKind,
    string ItemId,
    Guid ParticipantId,
    string Text,
    bool IncludeTitle = false
);
