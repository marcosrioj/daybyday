namespace DayByDay.Models.Mail.Dtos.Mail;

public sealed record MailSettingsRequestDto(
    string? Topic,
    string? Subscription,
    string? ServiceAccount,
    bool TriageEnabled,
    string? TaskListId,
    string Zone
);
