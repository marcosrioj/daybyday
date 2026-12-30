namespace DayByDay.Models.Planning.Dtos.Overview;

// UnreadRecent counts unread inbox messages of all mailboxes from the last 7 days, up to 50 for each. HasMore means there are
// more. Connected is false when no mailbox answered.
public sealed record TodayEmailDto(
    bool Connected,
    int UnreadRecent,
    bool HasMore,
    TodayEmailItemDto[] Subjects
);
