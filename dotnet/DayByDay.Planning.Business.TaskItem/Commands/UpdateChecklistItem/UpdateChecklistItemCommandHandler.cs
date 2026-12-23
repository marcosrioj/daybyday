using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateChecklistItem;

internal sealed class UpdateChecklistItemCommandHandler(ChecklistWrites checklist)
    : IRequestHandler<UpdateChecklistItemCommand, bool>
{
    public async Task<bool> Handle(UpdateChecklistItemCommand command, CancellationToken ct)
    {
        var request = command.Item;
        await using var open = await checklist.Begin(command.TaskId, null, ct);
        var item = open.Find(command.ItemId);
        if (request.Text != null)
        {
            item.Text = TaskRules.ItemText(request.Text);
        }
        if (request.Checked is { } done && done != item.Checked)
        {
            item.Checked = done;
            item.CheckedUtc = done ? open.Now : null;
        }
        if (request.Position is { } position && position != item.Position)
        {
            var target = Math.Clamp(position, 0, open.Items.Count - 1);
            open.Items.Remove(item);
            open.Items.Insert(target, item);
            for (var index = 0; index < open.Items.Count; index++)
            {
                open.Items[index].Position = index;
                open.Items[index].UpdatedUtc = open.Now;
            }
        }
        item.Version++;
        item.UpdatedUtc = open.Now;
        await checklist.Save(open, ct);
        return true;
    }
}
