using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchEvent;

internal sealed class PatchEventCommandHandler(EventStore store) : IRequestHandler<PatchEventCommand, string>
{
    public Task<string> Handle(PatchEventCommand request, CancellationToken ct) =>
        store.PatchEtag(request.Id, request.Patch, ct);
}
