using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RenameTaskList;

internal sealed class RenameTaskListCommandHandler(TaskStore store)
    : IRequestHandler<RenameTaskListCommand, string>
{
    public Task<string> Handle(RenameTaskListCommand request, CancellationToken ct) =>
        store.RenameList(request.Id, request.Title, ct);
}
