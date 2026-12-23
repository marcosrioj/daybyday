using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddChecklistItem;

internal sealed class AddChecklistItemCommandHandler(ChecklistWrites checklist)
    : IRequestHandler<AddChecklistItemCommand, string>
{
    public async Task<string> Handle(AddChecklistItemCommand command, CancellationToken ct)
    {
        var request = command.Item;
        await using var open = await checklist.Begin(command.TaskId, command.Etag, ct);
        if (open.Items.Count >= TaskRules.MaxItems)
        {
            throw TaskRules.TooManyItems();
        }
        var key = TaskRules.ItemKey(request.Key);
        if (key != null && open.Items.Any(item => item.NaturalKey == key))
        {
            throw ApiErrorException.Conflict;
        }
        var text = TaskRules.ItemText(request.Text);
        var position = Math.Clamp(request.Position ?? open.Items.Count, 0, open.Items.Count);
        foreach (var item in open.Items.Where(item => item.Position >= position))
        {
            item.Position++;
            item.Version++;
            item.UpdatedUtc = open.Now;
        }
        var row = open.Add(text, key, request.Checked, position);
        await checklist.Save(open, ct);
        return row.Id.ToString("D");
    }
}
