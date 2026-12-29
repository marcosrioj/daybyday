namespace DayByDay.Models.Sms.Dtos.Sms;

// Links a task or event to a conversation or takes the link away.
public sealed record SmsLinkRequestDto(bool Linked);
