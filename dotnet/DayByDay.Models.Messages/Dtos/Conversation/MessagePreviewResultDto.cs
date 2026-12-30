using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// A message as it would be sent. The part of its channel is set and the other one is null.
public sealed record MessagePreviewResultDto(
    string Channel,
    SmsPreviewResultDto? Sms,
    EmailPreviewDto? Email
);
