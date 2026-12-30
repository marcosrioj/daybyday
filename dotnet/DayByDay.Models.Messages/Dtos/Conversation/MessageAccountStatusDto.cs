using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// One account and what works with it now. Can names each thing that it can do, and Blocked why something else does not work.
// Problem is the first thing that keeps the whole account from working, or null. KeptUtc is when the user agreed that new
// mail is saved here, and null when it is not. Checked to Failed count what the last look at new mail came to.
public sealed record MessageAccountStatusDto(
    MessageAccountDto Account,
    bool Connected,
    string? Problem,
    string[] Can,
    MessageBlockedDto[] Blocked,
    DateTimeOffset? KeptUtc,
    bool KeptNoticeOld,
    DateTimeOffset? WatchedUntilUtc,
    DateTimeOffset? CheckedUtc,
    int Checked,
    int Skipped,
    int Ignored,
    int Created,
    int Failed,
    string? Error,
    int Messages,
    MailboxImportDto? Import
);
