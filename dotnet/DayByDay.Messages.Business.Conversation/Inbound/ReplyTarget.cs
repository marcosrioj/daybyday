namespace DayByDay.Messages.Business.Conversation.Inbound;

// The conversation that a text answers. Read says that OpenAI found out what the words mean, and Chosen that it chose
// between several things, so the user is told which one it was. Last is the conversation that a person's message belongs to
// when OpenAI does not count.
internal sealed record ReplyTarget(Guid ThreadId, bool Read = false, bool Chosen = false, Guid? Last = null);
