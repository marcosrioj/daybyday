using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTaskList;

internal sealed class CreateTaskListCommandHandler(TaskStore store)
    : IRequestHandler<CreateTaskListCommand, string>
{
    public Task<string> Handle(CreateTaskListCommand request, CancellationToken ct) =>
        store.CreateList(request.Title, ct);
}
