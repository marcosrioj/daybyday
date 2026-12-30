namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// What the host offers for live messages. It says whether a secret is there and never what it is. The addresses are public:
// an admin enters them at the provider.
internal interface ISmsSetup
{
    bool HasCredentials { get; }
    bool HasSigningSecret { get; }

    // Null without a public hostname.
    string? InboundUrl { get; }

    string? StatusUrl(string reference);
}
