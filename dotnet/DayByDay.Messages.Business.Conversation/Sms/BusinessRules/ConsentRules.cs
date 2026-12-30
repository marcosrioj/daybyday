using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// Whether a person agreed to messages for one purpose from one number, and what else can allow them. Holding the phone, or
// being in an address book, is neither.
internal static class ConsentRules
{
    // The latest record decides. An opt-out ends everything before it, also after the person writes START, so only a
    // consent that was given and recorded later counts.
    public static bool Covers(ConsentEntry? latest, DateTimeOffset? lastOptOut) =>
        latest is { Granted: true }
        && (lastOptOut == null || (latest.ObtainedUtc > lastOptOut && latest.RecordedUtc > lastOptOut));

    // A message to another person. Latest is the newest record for the present number, and said the newest one that the
    // person made themselves, for any number. The user answers for texting someone who said nothing, and for nobody whose
    // last word was no.
    public static Permission Decide(
        ConsentEntry? latest,
        ConsentEntry? said,
        DateTimeOffset? lastOptOut,
        bool responsible
    ) =>
        Covers(latest, lastOptOut) ? Permission.Consent
        : (said != null || lastOptOut != null) && !Covers(said, lastOptOut) ? Permission.Declined
        : responsible ? Permission.Responsibility
        : Permission.Missing;

    // Somebody who wrote first gets an answer in that conversation and nothing else. It needs nobody's responsibility, and
    // it changes nothing for a person whose last word was no.
    public static Permission Within(Permission permission, bool free) =>
        free && permission is Permission.Missing or Permission.Responsibility ? Permission.Asked : permission;

    public static bool Allows(Permission permission) =>
        permission is Permission.Consent or Permission.Responsibility or Permission.Asked;

    // The user ends a consent on the page as well, by removing the person. That is not a word of the person.
    public static bool IsOwnWord(ConsentEntry record) => record.Method != ConsentEntry.Web;
}
