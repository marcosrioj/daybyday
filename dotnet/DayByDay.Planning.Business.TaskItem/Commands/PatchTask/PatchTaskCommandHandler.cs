using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchTask;

internal sealed class PatchTaskCommandHandler(TaskStore store) : IRequestHandler<PatchTaskCommand, string>
{
    public Task<string> Handle(PatchTaskCommand request, CancellationToken ct) =>
        store.PatchEtag(request.Id, request.Patch, ct);
}
