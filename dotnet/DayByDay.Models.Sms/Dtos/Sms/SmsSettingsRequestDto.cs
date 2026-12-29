namespace DayByDay.Models.Sms.Dtos.Sms;

// The settings of the user's phone. Reminders, Commands, Forwarding and Previews are each a consent of its own. With
// Reading, OpenAI reads replies in a person's own words. With Sorting, which needs Reading, it also adds tasks and events
// from texts and links the conversations to those that exist. SenderName is the first and last name of the user, which
// starts every message to another person. With Responsibility the user answers for texting people who did not agree.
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
    bool Reading,
    bool Sorting,
    bool Responsibility,
    bool Paused,
    string NoticeVersion
);
