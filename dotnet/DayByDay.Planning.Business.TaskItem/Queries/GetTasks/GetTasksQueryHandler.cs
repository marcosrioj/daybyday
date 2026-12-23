using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTasks;

// Every task and list at once, in the order the app shows them.
internal sealed class GetTasksQueryHandler(TaskStore store) : IRequestHandler<GetTasksQuery, TaskPageDto>
{
    public async Task<TaskPageDto> Handle(GetTasksQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var lists = await store.Lists(db, ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == store.UserId && row.DeletedUtc == null)
            .OrderBy(row =>
                db.TaskLists.Where(list => list.Id == row.ListId).Select(list => list.Position).First()
            )
            .ThenBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Take(TaskStore.MaxTasks + 1)
            .ToArrayAsync(ct);
        if (rows.Length > TaskStore.MaxTasks)
        {
            throw ApiErrorException.Rejected(
                "invalid_page",
                "limit",
                $"There are more than {TaskStore.MaxTasks} tasks. Read them in pages with the task search."
            );
        }
        return new(lists, await store.Dtos(db, rows, ct));
    }
}
