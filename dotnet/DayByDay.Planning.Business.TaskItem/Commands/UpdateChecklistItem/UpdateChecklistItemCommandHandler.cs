using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateChecklistItem;

internal sealed class UpdateChecklistItemCommandHandler(TaskStore store)
    : IRequestHandler<UpdateChecklistItemCommand, bool>
{
    public Task<bool> Handle(UpdateChecklistItemCommand request, CancellationToken ct) =>
        store.UpdateItem(request.TaskId, request.ItemId, request.Item, ct);
}
