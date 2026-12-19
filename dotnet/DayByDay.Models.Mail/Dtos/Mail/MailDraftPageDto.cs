namespace DayByDay.Models.Mail.Dtos.Mail;

public sealed record MailDraftPageDto(
    MailDraftSummaryDto[] Drafts,
    string? NextPageToken,
    int ResultSizeEstimate
);
