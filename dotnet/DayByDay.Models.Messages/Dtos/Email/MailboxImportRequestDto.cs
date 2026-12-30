namespace DayByDay.Models.Messages.Dtos.Email;

// Copies the mail that came or was sent since then. It only reads the mailbox: nothing is sent, sorted, answered or marked as
// read. NoticeVersion is the version of the words that the user saw before agreeing.
public sealed record MailboxImportRequestDto(DateTimeOffset SinceUtc, string NoticeVersion);
