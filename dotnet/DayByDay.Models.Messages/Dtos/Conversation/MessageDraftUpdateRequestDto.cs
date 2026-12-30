using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// Replaces what a draft says. The one of its channel is set, with the version of the draft that the caller saw.
public sealed record MessageDraftUpdateRequestDto(
    EmailDraftUpdateRequestDto? Email = null,
    SmsDraftUpdateRequestDto? Sms = null
);
