namespace DayByDay.Planning;

public sealed record HistoryQuery(Guid Id) : IRequest<TaskItemDto[]>;
