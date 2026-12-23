using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTaskList;

internal sealed class CreateTaskListCommandHandler(
    TaskStore store,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<CreateTaskListCommand, string>
{
    public async Task<string> Handle(CreateTaskListCommand command, CancellationToken ct)
    {
        var title = TaskListRules.Title(command.Title);
        await using var db = await store.Open(ct);
        var lists = db.TaskLists.Where(row => row.UserId == store.UserId && row.DeletedUtc == null);
        if (await lists.CountAsync(ct) >= TaskListRules.MaxLists)
        {
            throw TaskListRules.Invalid("title", $"Use at most {TaskListRules.MaxLists} lists.");
        }
        if (await store.TitleTaken(db, title, null, ct))
        {
            throw TaskListRules.Taken();
        }
        var now = clock.GetUtcNow();
        var row = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = store.UserId,
            Title = title,
            Position = (await lists.MaxAsync(item => (int?)item.Position, ct) ?? -1) + 1,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            SyncState = SyncStates.LocalOnly,
        };
        db.TaskLists.Add(row);
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.Record("task_list_create", $"list={row.Id:D}");
        }
        return row.Id.ToString("D");
    }
}
