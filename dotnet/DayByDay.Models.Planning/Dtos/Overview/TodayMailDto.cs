namespace DayByDay.Models.Planning.Dtos.Overview;

// UnreadRecent counts unread inbox messages from the last 7 days, up to 50. HasMore means there are more.
public sealed record TodayMailDto(
    bool Connected,
    int UnreadRecent,
    bool HasMore,
    TodayMailItemDto[] Subjects
);
