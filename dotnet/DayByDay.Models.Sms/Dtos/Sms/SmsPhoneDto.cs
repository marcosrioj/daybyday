namespace DayByDay.Models.Sms.Dtos.Sms;

// The user's own phone, with its number masked. The quiet hours and the time of a day are written as HH:mm in Zone.
// Suppressed says that this phone opted out by STOP.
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
    bool Paused,
    bool Suppressed,
    int Version
);
