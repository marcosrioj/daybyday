using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RenameTaskList;

internal sealed class RenameTaskListCommandHandler(
    TaskStore store,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<RenameTaskListCommand, string>
{
    public async Task<string> Handle(RenameTaskListCommand command, CancellationToken ct)
    {
        var title = TaskListRules.Title(command.Title);
        await using var db = await store.Open(ct);
        var row = await store.FindList(db, command.Id, true, ct) ?? throw TaskStore.Missing();
        if (row.Title != title)
        {
            if (await store.TitleTaken(db, title, row.Id, ct))
            {
                throw TaskListRules.Taken();
            }
            var before = row.Title;
            row.Title = title;
            row.Version++;
            row.UpdatedUtc = clock.GetUtcNow();
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalId, row.SyncState);
            await PlanningWrites.Save(db, ct);
            if (log != null)
            {
                await log.Record(
                    "task_list_rename",
                    $"list={row.Id:D}",
                    new FieldChange("Name", before, title)
                );
            }
        }
        return row.Id.ToString("D");
    }
}
