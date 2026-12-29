namespace DayByDay.Models.Sms.Dtos.Sms;

// What text messages do for this user now. Mode is disabled, simulation or live. Stopped says that an admin stopped every
// message. Problem names the first thing that is missing before the user can connect a phone, or null. EarlierPhone is a
// phone that was connected in another mode and gets nothing now. Waiting counts once each conversation with something new or
// to review, and each message without a conversation. A conversation is deleted KeepDays after its last change.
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
    SmsParticipantDto[] Participants,
    string Currency,
    int SentToday,
    int DailyLimit,
    int Unread,
    int NeedsReview,
    int Waiting,
    int KeepDays
);
