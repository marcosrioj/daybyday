namespace DayByDay.Messages.Business.Conversation.Sms.Provider;

// Proves that a person holds a phone, with a one-time code that the provider makes, sends and checks. It is a service of its
// own, apart from the one that carries messages. DayByDay never knows the code before the person types it.
internal interface IPhoneVerifier
{
    // Sends a code. Starting again for the same phone while a code is valid sends it once more.
    Task<VerificationStart> Start(string number, string language);

    Task<VerificationCheck> Check(string reference, string number, string code);
}

// Reference is the provider's ID, or null when it refused. Reason says why in one word.
internal sealed record VerificationStart(string? Reference, string? Reason);

internal enum VerificationCheck
{
    Approved,
    Wrong,

    // The code was used, is too old or was tried too often. A new one is needed.
    Ended,
    Unavailable,
}
