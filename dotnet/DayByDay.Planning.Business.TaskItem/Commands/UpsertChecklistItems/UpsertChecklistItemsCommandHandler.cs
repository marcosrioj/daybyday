using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpsertChecklistItems;

// Finds each item by its key. A new key is added with the checked state given. An existing item takes the new text and
// keeps whatever checked state the user gave it.
internal sealed class UpsertChecklistItemsCommandHandler(ChecklistWrites checklist)
    : IRequestHandler<UpsertChecklistItemsCommand, ChecklistUpsertResultDto>
{
    public async Task<ChecklistUpsertResultDto> Handle(
        UpsertChecklistItemsCommand command,
        CancellationToken ct
    )
    {
        var rows = Batch.Items(command.Items);
        if (rows.GroupBy(row => row?.Key?.Trim(), StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            throw ApiErrorException.Rejected("invalid_batch", "items", "Use each key once.");
        }
        await using var open = await checklist.Begin(command.TaskId, command.Etag, ct);
        var outcomes = new List<(string Outcome, Guid Id)>();
        foreach (var row in rows)
        {
            var key = TaskRules.ItemKey(row?.Key) ?? throw TaskRules.Invalid("key", "Each item needs a key.");
            var text = TaskRules.ItemText(row!.Text);
            var item = open.Items.FirstOrDefault(item => item.NaturalKey == key);
            if (item == null)
            {
                if (open.Items.Count >= TaskRules.MaxItems)
                {
                    throw TaskRules.TooManyItems();
                }
                outcomes.Add(("created", open.Add(text, key, row.Checked, open.Items.Count).Id));
            }
            else if (item.Text != text)
            {
                item.Text = text;
                item.Version++;
                item.UpdatedUtc = open.Now;
                outcomes.Add(("updated", item.Id));
            }
            else
            {
                outcomes.Add(("unchanged", item.Id));
            }
        }
        var list = await checklist.Save(open, ct);
        var items = list.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        return new(
            outcomes.Count(done => done.Outcome == "created"),
            outcomes.Count(done => done.Outcome == "updated"),
            outcomes.Count(done => done.Outcome == "unchanged"),
            list.ItemsTotal,
            list.ItemsChecked,
            list.Etag,
            outcomes
                .Select(
                    (done, index) =>
                        new ChecklistItemResultDto(
                            index,
                            rows[index].Key,
                            done.Outcome,
                            items[done.Id.ToString("D")]
                        )
                )
                .ToArray()
        );
    }
}
