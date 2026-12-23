using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;

// A repeating task shows the dates its rule gives from the open task's scheduled date.
internal sealed class GetTaskOccurrencesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskOccurrencesQuery, TaskOccurrencePageDto>
{
    public async Task<TaskOccurrencePageDto> Handle(GetTaskOccurrencesQuery query, CancellationToken ct)
    {
        TaskFilter.Page(query.Offset, query.Limit ?? 1);
        EventRules.Range(query.From, query.To);
        await using var db = await store.Open(ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
                && row.DeletedUtc == null
                && !row.Completed
                && row.RecurrenceRule != null
                && row.DueDate != null
                && row.DueDate < query.To
            )
            .OrderBy(row => row.DueDate)
            .ThenBy(row => row.Id)
            .Take(TaskStore.MaxTasks)
            .ToArrayAsync(ct);
        var result = new List<TaskOccurrenceDto>();
        foreach (var row in rows)
        {
            if (RecurrenceRule.TryParse(row.RecurrenceRule) is not { } rule)
            {
                continue;
            }
            foreach (var date in rule.Dates(row.DueDate!.Value, query.From, query.To))
            {
                result.Add(
                    new(row.Id.ToString("D"), row.ListId.ToString("D"), row.Title, date, row.RecurrenceRule!)
                );
            }
        }
        var dates = result
            .OrderBy(item => item.ScheduledDate)
            .ThenBy(item => item.Title, StringComparer.Ordinal)
            .Skip(query.Offset);
        return query.Limit is { } limit
            ? new(dates.Take(limit).ToArray(), result.Count - query.Offset > limit)
            : new(dates.ToArray());
    }
}
