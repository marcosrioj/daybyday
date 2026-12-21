using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTaskList;

internal sealed record DeleteTaskListCommand(string Id, string? MoveToListId, bool DeleteTasks)
    : IRequest<bool>;
