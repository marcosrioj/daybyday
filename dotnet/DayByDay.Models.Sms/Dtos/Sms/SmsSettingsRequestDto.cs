namespace DayByDay.Models.Sms.Dtos.Sms;

// The settings of the user's phone. Each of the four choices is a consent of its own.
public sealed record SmsSettingsRequestDto(
    int Version,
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
    string NoticeVersion
);
