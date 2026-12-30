namespace DayByDay.Models.Messages.Dtos.Email;

public sealed record EmailDraftPageDto(
    Guid AccountId,
    EmailDraftSummaryDto[] Drafts,
    string? NextPageToken,
    int ResultSizeEstimate
);
