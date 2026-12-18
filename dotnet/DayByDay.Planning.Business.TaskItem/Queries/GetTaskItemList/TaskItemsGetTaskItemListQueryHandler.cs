using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskItemList;

public sealed class TaskItemsGetTaskItemListQueryHandler(PlanningDbContext dbContext, Vault vault)
    : IRequestHandler<TaskItemsGetTaskItemListQuery, TaskItemDto[]>
{
    public async Task<TaskItemDto[]> Handle(TaskItemsGetTaskItemListQuery query, CancellationToken ct)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > 200)
        {
            throw new ApiErrorException("invalid_page");
        }

        var rows = await dbContext
            .Items.AsNoTracking()
            .OrderByDescending(item => item.CreatedUtc)
            .ThenBy(item => item.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(item => new
            {
                item.Id,
                item.Version,
                item.Payload,
            })
            .ToArrayAsync(ct);

        return rows.Select(row => vault.Decrypt<TaskItemDto>($"item/{row.Id}/{row.Version}", row.Payload))
            .ToArray();
    }
}
