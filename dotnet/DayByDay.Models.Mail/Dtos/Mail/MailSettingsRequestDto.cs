namespace DayByDay.Models.Mail.Dtos.Mail;

// How the user's own mail is sorted.
public sealed record MailSettingsRequestDto(bool TriageEnabled, string? TaskListId, string Zone);
