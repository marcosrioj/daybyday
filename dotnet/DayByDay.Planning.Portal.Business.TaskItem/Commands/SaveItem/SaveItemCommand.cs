namespace DayByDay.Planning;

public sealed record SaveItemCommand(TaskItemDto Value, bool Create) : IRequest<Guid>;
