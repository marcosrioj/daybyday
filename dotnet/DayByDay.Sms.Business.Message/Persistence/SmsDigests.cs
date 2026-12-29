using DayByDay.Security.Common.Domain;

namespace DayByDay.Sms.Business.Message.Persistence;

// The digest that finds a phone. The same phone has one digest in the whole installation, because an opt-out and a limit
// count for the phone and not for the user who wrote to it.
internal static class SmsDigests
{
    public static string Phone(ILookupDigest digest, string number) => digest.Of(number, "sms.phone");

    public static string Code(ILookupDigest digest, string code) => digest.Of(code, "sms.code");

    // Who or what a limit counts, so that a counter names nobody.
    public static string Subject(ILookupDigest digest, string subject) => digest.Of(subject, "sms.counter");
}
