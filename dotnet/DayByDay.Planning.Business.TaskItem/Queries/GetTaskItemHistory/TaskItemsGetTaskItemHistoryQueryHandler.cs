using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskItemHistory;

public sealed class TaskItemsGetTaskItemHistoryQueryHandler(PlanningDbContext dbContext, Vault vault)
    : IRequestHandler<TaskItemsGetTaskItemHistoryQuery, TaskItemDto[]>
{
    public async Task<TaskItemDto[]> Handle(TaskItemsGetTaskItemHistoryQuery query, CancellationToken ct)
    {
        LocalTaskFixture.RequireEnabled();
        var rows = await dbContext
            .History.AsNoTracking()
            .Where(item => item.Id == query.Id)
            .OrderByDescending(item => item.Version)
            .Take(100)
            .Select(item => new { item.Version, item.Payload })
            .ToArrayAsync(ct);

        return rows.Select(row =>
                vault.Decrypt<TaskItemDto>($"history/{query.Id}/{row.Version}", row.Payload)
            )
            .Where(item => item.Kind == "task")
            .ToArray();
    }
}
