using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskItemList;

public sealed class TaskItemsGetTaskItemListQueryHandler(TaskPageReader tasks)
    : IRequestHandler<TaskItemsGetTaskItemListQuery, TaskItemDto[]>
{
    public async Task<TaskItemDto[]> Handle(TaskItemsGetTaskItemListQuery query, CancellationToken ct)
    {
        if (query.Offset < 0 || query.Limit is < 1 or > TaskPageReader.PageSize)
        {
            throw new ApiErrorException("invalid_page");
        }

        LocalTaskFixture.RequireEnabled();
        return await tasks.Read(query.Offset, query.Limit).ToArrayAsync(ct);
    }
}
