using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetChecklist;

internal sealed class GetChecklistQueryHandler(TaskStore store)
    : IRequestHandler<GetChecklistQuery, ChecklistDto>
{
    public async Task<ChecklistDto> Handle(GetChecklistQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var task = await store.FindTask(db, query.TaskId, false, ct) ?? throw TaskStore.Missing();
        return TaskStore.ToDto(task, await store.Items(db, task.Id, ct));
    }
}
