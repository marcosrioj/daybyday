namespace DayByDay.Planning;

public sealed record ListItemsQuery(int Offset, int Limit) : IRequest<TaskItemDto[]>;
