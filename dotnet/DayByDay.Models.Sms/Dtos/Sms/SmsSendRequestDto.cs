namespace DayByDay.Models.Sms.Dtos.Sms;

// Approval is the value of the preview that the person agreed to. Another text, item or recipient has another one.
public sealed record SmsSendRequestDto(string Approval);
