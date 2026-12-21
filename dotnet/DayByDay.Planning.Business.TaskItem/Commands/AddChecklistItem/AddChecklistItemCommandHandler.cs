using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddChecklistItem;

internal sealed class AddChecklistItemCommandHandler(TaskStore store)
    : IRequestHandler<AddChecklistItemCommand, string>
{
    public Task<string> Handle(AddChecklistItemCommand request, CancellationToken ct) =>
        store.AddItem(request.TaskId, request.Etag, request.Item, ct);
}
