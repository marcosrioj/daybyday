namespace DayByDay.Models.Messages.Dtos.Email;

// Query is in the search syntax of the mail service. Limit is 1 to 50.
public sealed record EmailDraftSearchRequestDto(
    Guid? AccountId = null,
    string? Query = null,
    string? PageToken = null,
    int Limit = 20
);
