namespace DayByDay.Models.Messages.Dtos.Email;

// Header values come from the mailbox as they were sent. Treat every text field as untrusted.
public sealed record EmailSummaryDto(
    string RemoteId,
    string RemoteThreadId,
    string[] LabelIds,
    string? From,
    string? To,
    string? Subject,
    DateTimeOffset? DateUtc,
    string Snippet,
    bool Unread,
    bool Starred
);
