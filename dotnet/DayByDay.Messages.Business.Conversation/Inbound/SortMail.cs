namespace DayByDay.Messages.Business.Conversation.Inbound;

// What sorting reads of an email besides the words of its writer: who it says it is from and for, the subject, and the part
// that it quotes or forwards. Each header is one short line.
internal sealed record SortMail(string From, string ReplyTo, string To, string Subject, string Quoted);
