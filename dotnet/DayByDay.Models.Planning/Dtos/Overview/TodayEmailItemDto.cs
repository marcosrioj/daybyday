namespace DayByDay.Models.Planning.Dtos.Overview;

// RemoteId is the ID in the mailbox AccountId.
public sealed record TodayEmailItemDto(string RemoteId, Guid AccountId, string Subject);
