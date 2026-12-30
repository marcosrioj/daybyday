namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// A service that sends and receives text messages. Its own names, formats and SDK stay behind this interface.
internal interface ISmsProvider
{
    // The name that rows keep, such as twilio or simulated.
    string Name { get; }

    // The account that messages are sent with, or null when none is configured.
    string? Account { get; }

    // Sends one message once. It never tries again by itself.
    Task<SendResult> Send(OutboundSms message);

    // The present state of a message, or null when the provider does not have it. Throws sms_provider_unavailable.
    Task<SmsReport?> Fetch(string messageId);

    // Messages that the provider has with exactly this sender, phone and text since a time. It is how a message whose
    // answer was lost is found.
    Task<SmsReport[]> Find(OutboundSms message, DateTimeOffset since);

    // What arrived at a number since a time, for messages that never reached DayByDay.
    Task<InboundSms[]> Received(string number, DateTimeOffset since);
}
