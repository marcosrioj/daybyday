namespace DayByDay.Mail.Business.Message.Sync;

// A mailbox of a provider has mail after this position.
internal sealed record MailNotice(string Provider, string Email, string Position);
