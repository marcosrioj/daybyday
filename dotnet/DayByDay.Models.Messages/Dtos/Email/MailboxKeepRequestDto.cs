namespace DayByDay.Models.Messages.Dtos.Email;

// Whether new mail of a mailbox is saved here. NoticeVersion is the version of the words that the user saw before agreeing.
public sealed record MailboxKeepRequestDto(bool Keep, string? NoticeVersion = null);
