namespace DayByDay.Models.Messages.Dtos.Email;

// Query is in the search syntax of the mail service, for Gmail such as "from:sender@example.com is:unread newer_than:7d".
// PageToken continues a search of the same mailbox. Limit is 1 to 50.
public sealed record EmailSearchRequestDto(
    Guid? AccountId = null,
    string? Query = null,
    string[]? LabelIds = null,
    bool IncludeSpamTrash = false,
    string? PageToken = null,
    int Limit = 20
);
