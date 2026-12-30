using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// The message to look at before anything is saved or sent. Exactly one of the two is set.
public sealed record MessagePreviewRequestDto(
    EmailSendRequestDto? Email = null,
    SmsPreviewRequestDto? Sms = null
);
