namespace DayByDay.Messages.Business.Conversation.Sms.Abstractions;

// A request from the provider as it came: every field of its form, its headers and, for a status, the reference that its
// address ends with. Nothing in it is trusted before the provider's signature over all of it was checked.
public sealed record SmsCallback(
    IReadOnlyList<KeyValuePair<string, string>> Fields,
    IReadOnlyDictionary<string, string> Headers,
    string? Reference = null
);
