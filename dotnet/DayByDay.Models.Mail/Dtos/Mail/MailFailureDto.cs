namespace DayByDay.Models.Mail.Dtos.Mail;

// One message that could not be sorted. Code is a stable reason without provider text.
public sealed record MailFailureDto(string MessageId, DateTimeOffset FailedUtc, string Code);
