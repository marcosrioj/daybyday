using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// Whether a person agreed to messages for one purpose from one number. Holding the phone, or being in an address book, is
// not consent.
internal static class ConsentRules
{
    // The latest record decides. An opt-out ends every consent before it, also after the person writes START, so only a
    // consent that was given and recorded later counts.
    public static bool Covers(ConsentEntry? latest, DateTimeOffset? lastOptOut) =>
        latest is { Granted: true }
        && (lastOptOut == null || (latest.ObtainedUtc > lastOptOut && latest.RecordedUtc > lastOptOut));
}
