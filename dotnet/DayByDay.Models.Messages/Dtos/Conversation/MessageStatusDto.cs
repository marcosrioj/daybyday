using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// What messages can do for this user now, by account. Channels are the ones that the caller may read. Waiting counts once
// each linked conversation with something new or to review. Unread and NeedsReview still cover the whole inbox.
// UnlinkedKeepDays applies after successful AI sorting. KeepDays is the general limit after a conversation's last change.
// KeepingNotice is the version of the words that a user agrees to before the mail of an
// account is saved. Sms says more about text messages and is null for a caller that may not read them.
public sealed record MessageStatusDto(
    MessageAccountStatusDto[] Accounts,
    string[] Channels,
    int Unread,
    int NeedsReview,
    int Waiting,
    int Drafts,
    int KeepDays,
    int UnlinkedKeepDays,
    string KeepingNotice,
    EmailBoundsDto Email,
    SmsStatusDto? Sms,
    bool HasHistory
);
