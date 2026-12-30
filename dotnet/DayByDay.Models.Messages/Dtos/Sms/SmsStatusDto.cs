using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Models.Messages.Dtos.Sms;

// What text messages do for this user now. Mode is disabled, simulation or live. Stopped says that an admin stopped every
// message. Problem names the first thing that is missing before the user can connect a phone, or null. EarlierPhone is a
// phone that was connected in another mode and gets nothing now.
public sealed record SmsStatusDto(
    string Mode,
    bool Stopped,
    string? Problem,
    string NoticeVersion,
    SmsFeaturesDto Features,
    SmsServiceNumberDto? ServiceNumber,
    SmsPhoneDto? Phone,
    string? EarlierPhone,
    SmsVerificationDto? Verification,
    MessageParticipantDto[] Participants,
    string Currency,
    int SentToday,
    int DailyLimit
);
