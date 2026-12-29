namespace DayByDay.Models.Sms.Dtos.Sms;

// Messages that could not be tied to one conversation with certainty. DayByDay did nothing with them.
public sealed record SmsReviewPageDto(SmsMessageDto[] Items, bool HasMore, int Total);
