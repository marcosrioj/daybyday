using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTask;

internal sealed class GetTaskQueryHandler(TaskStore store) : IRequestHandler<GetTaskQuery, TaskDto>
{
    public async Task<TaskDto> Handle(GetTaskQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row = await store.FindTask(db, query.Id, false, ct) ?? throw TaskStore.Missing();
        if (!string.IsNullOrEmpty(query.ListId))
        {
            var list = await store.FindList(db, query.ListId, false, ct);
            if (list == null || list.Id != row.ListId)
            {
                throw TaskStore.Missing();
            }
        }
        return (await store.Dtos(db, [row], ct))[0];
    }
}
