namespace DayByDay.Models.Messages.Dtos.Sms;

// Agreed must be true: the person asks for one text message with a code on this number. NoticeVersion is the text they saw.
public sealed record SmsVerificationRequestDto(string Number, bool Agreed, string NoticeVersion);
