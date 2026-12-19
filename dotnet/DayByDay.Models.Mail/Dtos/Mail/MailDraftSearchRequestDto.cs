namespace DayByDay.Models.Mail.Dtos.Mail;

// Query uses Gmail search syntax. Limit is 1–50.
public sealed record MailDraftSearchRequestDto(
    string? Query = null,
    string? PageToken = null,
    int Limit = 20
);
