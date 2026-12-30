namespace DayByDay.Models.Messages.Dtos.Settings;

// What OpenAI may do with the user's messages. The first scope counts for all messages, then come the channels, and each
// account after its channel. Limits are counted for the user over all accounts. NoticeVersion names the words that the user
// agrees to before OpenAI reads the messages of an account.
public sealed record MessageAiDto(
    string NoticeVersion,
    MessageAiScopeDto[] Scopes,
    MessageAiLimitDto[] Limits
);
