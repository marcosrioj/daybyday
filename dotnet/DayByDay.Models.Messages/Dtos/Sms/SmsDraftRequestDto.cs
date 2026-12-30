namespace DayByDay.Models.Messages.Dtos.Sms;

// A message to one person about one task or event. The person is a participant from the list or a phone number. Nobody is
// registered first: a new number joins the list with its message, so that an answer finds the conversation and an opt-out
// holds. Name is for the user only and may be missing. Language is en or fr, decides the fixed words of a message and is
// English when it is missing. A number that is on the list already stays the same participant. IncludeTitle puts the title
// of the item in the message.
public sealed record SmsDraftRequestDto(
    string ItemKind,
    string ItemId,
    string Text,
    Guid? ParticipantId = null,
    string? Number = null,
    string? Name = null,
    string? Language = null,
    bool IncludeTitle = false
);
