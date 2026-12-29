namespace DayByDay.Models.Sms.Dtos.Sms;

public sealed record SmsThreadPageDto(SmsThreadSummaryDto[] Items, bool HasMore, int Total);
