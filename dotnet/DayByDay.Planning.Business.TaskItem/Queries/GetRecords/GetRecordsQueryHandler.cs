using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetRecords;

// The present titles and times of the tasks and events that another feature points to, read together. Whoever keeps an ID
// learns from the answer which of its records are gone.
internal sealed class GetRecordsQueryHandler(TaskStore tasks, EventStore events)
    : IRequestHandler<GetRecordsQuery, RecordSummaryDto[]>
{
    public async Task<RecordSummaryDto[]> Handle(GetRecordsQuery query, CancellationToken ct)
    {
        var taskIds = query.TaskIds ?? [];
        var eventIds = query.EventIds ?? [];
        if (taskIds.Length + eventIds.Length > PlanningLimits.MaxRecords)
        {
            throw ApiErrorException.Rejected(
                "invalid_batch",
                "ids",
                $"Ask for at most {PlanningLimits.MaxRecords} records."
            );
        }
        var ids = taskIds
            .Select(id => Guid.TryParse(id, out var guid) ? guid : Guid.Empty)
            .Distinct()
            .ToArray();
        await using var db = await tasks.Open(ct);
        var found = await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == tasks.UserId && row.DeletedUtc == null && ids.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                row.Title,
                row.DueDate,
            })
            .ToArrayAsync(ct);
        return
        [
            .. found.Select(row => new RecordSummaryDto(
                "task",
                row.Id.ToString("D"),
                row.Title,
                null,
                null,
                row.DueDate
            )),
            .. (await events.Find(db, eventIds, ct)).Select(item => new RecordSummaryDto(
                "event",
                item.Id,
                item.Row.Title,
                item.StartUtc,
                item.EndUtc,
                item.StartDate
            )),
        ];
    }
}
