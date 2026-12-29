namespace DayByDay.Sms.Business.Message.Receive;

// The conversation that a text belongs to. Read says that OpenAI found out what the words mean, and Chosen that it chose
// between several things, so the user is told which one it was.
internal sealed record SmsTarget(Guid ThreadId, bool Read = false, bool Chosen = false);
