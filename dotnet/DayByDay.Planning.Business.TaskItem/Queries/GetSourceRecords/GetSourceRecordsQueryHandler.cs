using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSourceRecords;

// A record is found by the ID that its source gives it, also after a copy at another provider took the place of the source
// in its row, and an older one by the source that its row still names.
internal sealed class GetSourceRecordsQueryHandler(TaskStore store)
    : IRequestHandler<GetSourceRecordsQuery, SourceRecordDto[]>
{
    public async Task<SourceRecordDto[]> Handle(GetSourceRecordsQuery query, CancellationToken ct)
    {
        if (query.ExternalIds.Length > PlanningLimits.MaxRecords)
        {
            throw ApiErrorException.Rejected(
                "invalid_batch",
                "externalIds",
                $"Ask for at most {PlanningLimits.MaxRecords} records."
            );
        }
        // An ID that no record can have is left out.
        var sources = query
            .ExternalIds.Where(id =>
                id.Length is > 0 and <= RecordSource.MaxExternalId && !id.Any(char.IsControl)
            )
            .Distinct(StringComparer.Ordinal)
            .Select(id => new RecordSource(query.Provider, id))
            .ToArray();
        var names = sources.Select(source => source.ExternalId).ToArray();
        await using var db = await store.Open(ct);
        var tasks = Ids(sources, PlanningHistory.Task);
        var events = Ids(sources, PlanningHistory.Event);
        var taskIds = tasks.Keys.ToArray();
        var eventIds = events.Keys.ToArray();
        var foundTasks = await db
            .Tasks.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
                && row.DeletedUtc == null
                && (
                    taskIds.Contains(row.Id)
                    || (row.Provider == query.Provider && names.Contains(row.ExternalId!))
                )
            )
            .Select(row => new { row.Id, row.ExternalId })
            .ToArrayAsync(ct);
        var foundEvents = await db
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == store.UserId
                && row.DeletedUtc == null
                && row.SeriesId == null
                && (
                    eventIds.Contains(row.Id)
                    || (row.Provider == query.Provider && names.Contains(row.ExternalId!))
                )
            )
            .Select(row => new { row.Id, row.ExternalId })
            .ToArrayAsync(ct);
        return
        [
            .. foundTasks.Select(row => new SourceRecordDto(
                tasks.GetValueOrDefault(row.Id) ?? row.ExternalId!,
                PlanningHistory.Task,
                row.Id.ToString("D")
            )),
            .. foundEvents.Select(row => new SourceRecordDto(
                events.GetValueOrDefault(row.Id) ?? row.ExternalId!,
                PlanningHistory.Event,
                row.Id.ToString("N")
            )),
        ];
    }

    private Dictionary<Guid, string> Ids(RecordSource[] sources, string kind) =>
        sources
            .SelectMany(source => source.Ids(store.UserId, kind).Select(id => (id, source.ExternalId)))
            .ToDictionary(pair => pair.id, pair => pair.ExternalId);
}
