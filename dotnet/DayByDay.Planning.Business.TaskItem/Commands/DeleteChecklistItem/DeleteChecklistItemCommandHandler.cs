using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteChecklistItem;

internal sealed class DeleteChecklistItemCommandHandler(TaskStore store)
    : IRequestHandler<DeleteChecklistItemCommand, bool>
{
    public Task<bool> Handle(DeleteChecklistItemCommand request, CancellationToken ct) =>
        store.DeleteItem(request.TaskId, request.ItemId, ct);
}
