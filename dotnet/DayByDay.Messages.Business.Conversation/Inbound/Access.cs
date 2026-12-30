namespace DayByDay.Messages.Business.Conversation.Inbound;

// The account of the user through which a message of theirs may do something, such as their verified phone with the number
// it writes to. Zone is the one in which they read times there.
internal abstract record Access(TimeZoneInfo Zone);
