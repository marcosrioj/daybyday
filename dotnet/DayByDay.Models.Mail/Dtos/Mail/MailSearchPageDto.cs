namespace DayByDay.Models.Mail.Dtos.Mail;

// NextPageToken is null on the last page. ResultSizeEstimate is Gmail's approximate total.
public sealed record MailSearchPageDto(
    MailSummaryDto[] Messages,
    string? NextPageToken,
    int ResultSizeEstimate
);
