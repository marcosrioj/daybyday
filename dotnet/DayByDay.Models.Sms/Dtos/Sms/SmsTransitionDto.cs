namespace DayByDay.Models.Sms.Dtos.Sms;

// One status of the provider. Source is request, callback or check.
public sealed record SmsTransitionDto(string Status, string Source, int? ErrorCode, DateTimeOffset TimeUtc);
