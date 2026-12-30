namespace DayByDay.Models.Messages.Dtos.Email;

// AccountId is the mailbox that was searched. NextPageToken is null on the last page. ResultSizeEstimate is the approximate
// total that the mail service gives.
public sealed record EmailSearchPageDto(
    Guid AccountId,
    EmailSummaryDto[] Messages,
    string? NextPageToken,
    int ResultSizeEstimate
);
