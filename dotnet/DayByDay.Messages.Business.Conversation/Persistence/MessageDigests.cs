using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// The digests that find a person or an email without reading what is encrypted. The same phone has one digest in the whole
// installation, because an opt-out and a limit count for the phone and not for the user who wrote to it. The rows that hold
// them belong to one user each.
internal static class MessageDigests
{
    public static string Phone(ILookupDigest digest, string number) => digest.Of(number, "sms.phone");

    // Capitals make no difference in an address, as far as anybody uses them.
    public static string Address(ILookupDigest digest, string address) =>
        digest.Of(address.Trim().ToLowerInvariant(), "messages.email.address");

    // The Message-ID of an email, by which an answer names it.
    public static string Header(ILookupDigest digest, string id) => digest.Of(id, "messages.email.header");

    // Who or what a limit counts, so that a counter names nobody.
    public static string Subject(ILookupDigest digest, string subject) => digest.Of(subject, "sms.counter");
}
