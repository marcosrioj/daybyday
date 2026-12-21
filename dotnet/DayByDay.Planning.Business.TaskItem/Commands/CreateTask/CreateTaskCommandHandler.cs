using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTask;

internal sealed class CreateTaskCommandHandler(TaskStore store) : IRequestHandler<CreateTaskCommand, string>
{
    public Task<string> Handle(CreateTaskCommand request, CancellationToken ct) =>
        store.Create(request.Request, ct);
}
