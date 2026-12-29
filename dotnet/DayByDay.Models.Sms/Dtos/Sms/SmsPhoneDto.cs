namespace DayByDay.Models.Sms.Dtos.Sms;

// The user's own phone, with its number masked. The quiet hours and the time of a day are written as HH:mm in Zone.
// With Reading, OpenAI reads replies in a person's own words. With Sorting, which needs Reading, it also adds tasks and events
// from texts and links the conversations to those that exist. ResponsibleSinceUtc is when the user took the responsibility
// for texting people who did not agree, or null. Suppressed says that this phone opted out by STOP.
public sealed record SmsPhoneDto(
    string MaskedNumber,
    DateTimeOffset VerifiedUtc,
    string Zone,
    string QuietFrom,
    string QuietTo,
    int LeadMinutes,
    string DayTime,
    string SenderName,
    bool Reminders,
    bool Commands,
    bool Forwarding,
    bool Previews,
    bool Reading,
    bool Sorting,
    DateTimeOffset? ResponsibleSinceUtc,
    bool Paused,
    bool Suppressed,
    int Version
);
