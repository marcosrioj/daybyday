using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteChecklistItem;

internal sealed class DeleteChecklistItemCommandHandler(ChecklistWrites checklist)
    : IRequestHandler<DeleteChecklistItemCommand, bool>
{
    public async Task<bool> Handle(DeleteChecklistItemCommand command, CancellationToken ct)
    {
        await using var open = await checklist.Begin(command.TaskId, null, ct);
        var item = open.Find(command.ItemId);
        open.Db.TaskItems.Remove(item);
        open.Items.Remove(item);
        for (var index = 0; index < open.Items.Count; index++)
        {
            if (open.Items[index].Position != index)
            {
                open.Items[index].Position = index;
                open.Items[index].Version++;
                open.Items[index].UpdatedUtc = open.Now;
            }
        }
        await checklist.Save(open, ct);
        return true;
    }
}
