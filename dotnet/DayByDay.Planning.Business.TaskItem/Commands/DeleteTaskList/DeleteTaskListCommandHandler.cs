using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTaskList;

internal sealed class DeleteTaskListCommandHandler(TaskStore store)
    : IRequestHandler<DeleteTaskListCommand, bool>
{
    public Task<bool> Handle(DeleteTaskListCommand request, CancellationToken ct) =>
        store.DeleteList(request.Id, request.MoveToListId, request.DeleteTasks, ct);
}
