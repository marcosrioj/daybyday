namespace DayByDay.Models.Mail.Dtos.Mail;

// Query uses Gmail search syntax, such as "from:sender@example.com is:unread newer_than:7d".
// PageToken continues a previous search. Limit is 1–50.
public sealed record MailSearchRequestDto(
    string? Query = null,
    string[]? LabelIds = null,
    bool IncludeSpamTrash = false,
    string? PageToken = null,
    int Limit = 20
);
