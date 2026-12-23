using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Configurations;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;

// One page of the tasks that match every filter. Filters, search and paging happen in the database.
internal sealed class SearchTasksQueryHandler(TaskStore store)
    : IRequestHandler<SearchTasksQuery, TaskQueryPageDto>
{
    public async Task<TaskQueryPageDto> Handle(SearchTasksQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        TaskFilter.Validate(filter);
        await using var db = await store.Open(ct);
        var lists = await store.Lists(db, ct);
        var rows = db.Tasks.AsNoTracking().Where(row => row.UserId == store.UserId && row.DeletedUtc == null);
        if (filter.ListId != null)
        {
            var list = await store.FindList(db, filter.ListId, false, ct);
            if (list == null)
            {
                return new(lists, [], false, 0);
            }
            var listId = list.Id;
            rows = rows.Where(row => row.ListId == listId);
        }
        if (filter.Status is "open")
        {
            rows = rows.Where(row => !row.Completed);
        }
        else if (filter.Status is "completed")
        {
            rows = rows.Where(row => row.Completed);
        }
        if (filter.DueFrom != null || filter.DueTo != null)
        {
            var from = filter.DueFrom ?? DateOnly.MinValue;
            var to = filter.DueTo ?? DateOnly.MaxValue;
            rows = rows.Where(row => row.DueDate != null && row.DueDate >= from && row.DueDate <= to);
        }
        if (filter.DeadlineFrom != null || filter.DeadlineTo != null)
        {
            var from = filter.DeadlineFrom ?? DateOnly.MinValue;
            var to = filter.DeadlineTo ?? DateOnly.MaxValue;
            rows = rows.Where(row => row.Deadline != null && row.Deadline >= from && row.Deadline <= to);
        }
        if (TaskFilter.Search(filter) != null)
        {
            var term = AccentFolding.Pattern(AccentFolding.Fold(filter.Search!.Trim()));
            const string collation = "pg_unicode_fast";
            rows = rows.Where(row =>
                EF.Functions.ILike(
                    EF.Functions.Collate(EF.Property<string>(row, TaskSearch.Title), collation),
                    term,
                    "!"
                )
                || EF.Functions.ILike(
                    EF.Functions.Collate(EF.Property<string>(row, TaskSearch.Description), collation),
                    term,
                    "!"
                )
            );
        }
        var total = await rows.CountAsync(ct);
        var page = await rows.OrderBy(row =>
                db.TaskLists.Where(list => list.Id == row.ListId).Select(list => list.Position).First()
            )
            .ThenBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Skip(filter.Offset)
            .Take(filter.Limit + 1)
            .ToArrayAsync(ct);
        var tasks = await store.Dtos(db, page.Take(filter.Limit).ToArray(), ct);
        object[] result = TaskFilter.Summary(filter)
            ? tasks.Select(task => (object)TaskFilter.ToSummary(task)).ToArray()
            : tasks.Cast<object>().ToArray();
        return new(lists, result, page.Length > filter.Limit, total);
    }
}
