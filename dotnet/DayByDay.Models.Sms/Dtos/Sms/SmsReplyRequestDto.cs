namespace DayByDay.Models.Sms.Dtos.Sms;

// An answer to the participant of a conversation. Without Approval nothing is sent, and the answer describes the message.
public sealed record SmsReplyRequestDto(string Text, string? Approval = null);
