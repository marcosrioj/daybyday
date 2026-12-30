namespace DayByDay.Models.Messages.Dtos.Admin;

// Failures of the last seven days by reason. Code is the provider's, when there is one.
public sealed record SmsErrorDto(string Reason, int? Code, int Count, DateTimeOffset LastUtc);
