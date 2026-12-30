using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// A draft of an email or of a text message. Exactly one of the two is set.
public sealed record MessageDraftRequestDto(
    EmailDraftRequestDto? Email = null,
    SmsDraftRequestDto? Sms = null
);
