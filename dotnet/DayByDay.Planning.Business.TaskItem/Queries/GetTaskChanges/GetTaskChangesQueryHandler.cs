using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;

// Tasks that changed after an instant, deletions included. A deletion keeps only the fields the tombstone holds.
internal sealed class GetTaskChangesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskChangesQuery, TaskChangePageDto>
{
    public async Task<TaskChangePageDto> Handle(GetTaskChangesQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var rows = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == store.UserId && row.UpdatedUtc >= query.SinceUtc)
            .OrderBy(row => row.UpdatedUtc)
            .ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Id,
                row.ListId,
                row.Title,
                row.Completed,
                row.DeletedUtc,
                row.UpdatedUtc,
                row.CompletedUtc,
                row.CreatedUtc,
            })
            .Take(TaskStore.MaxTasks + 1)
            .ToArrayAsync(ct);
        if (rows.Length > TaskStore.MaxTasks)
        {
            throw ApiErrorException.Rejected(
                "invalid_page",
                "since",
                $"More than {TaskStore.MaxTasks} tasks changed since then. Start again from now."
            );
        }
        return new(
            rows.Select(row => new TaskChangeDto(
                    row.Id.ToString("D"),
                    row.ListId.ToString("D"),
                    row.Title,
                    row.Completed,
                    row.DeletedUtc != null,
                    row.UpdatedUtc,
                    row.CompletedUtc,
                    row.CreatedUtc
                ))
                .ToArray()
        );
    }
}
