namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// One message to send. Reference is the random name of this attempt, which the status address carries.
internal sealed record OutboundSms(
    string From,
    string ServiceId,
    string To,
    string Text,
    string Reference,
    TimeSpan Validity
);

// What the provider says about a message it has. Segments and price are null until it knows them.
internal sealed record SmsReport(
    string MessageId,
    string Status,
    int? ErrorCode = null,
    int? Segments = null,
    long? PriceMicros = null,
    string? Currency = null
);

// How a request to send ended.
internal abstract record SendResult
{
    // The provider has the message.
    public sealed record Accepted(SmsReport Report) : SendResult;

    // The provider does not have it, which is certain. Retry says that the same request can work later.
    public sealed record Refused(int? Code, bool Retry) : SendResult;

    // Nobody knows. The message may be on its way, so it is looked for and never sent again.
    public sealed record Uncertain : SendResult;
}

// A message that arrived. Control is stop, start or help when the provider already acted on it.
internal sealed record InboundSms(
    string Provider,
    string Account,
    string MessageId,
    string? ServiceId,
    string From,
    string To,
    string Text,
    int Files,
    int Segments,
    string? Control
);
