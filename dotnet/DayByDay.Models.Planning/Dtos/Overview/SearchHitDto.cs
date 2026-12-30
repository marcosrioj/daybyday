namespace DayByDay.Models.Planning.Dtos.Overview;

// AccountId names the mailbox of an email, whose Id is the one in that mailbox. It is null for everything else.
public sealed record SearchHitDto(
    string Id,
    string Title,
    string? Date,
    string Snippet,
    Guid? AccountId = null
);
