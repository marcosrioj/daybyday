using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetRecordVersions;

// The history of tasks, events or questions, newest first, of one record or of every record of a kind.
internal sealed class GetRecordVersionsQueryHandler(TaskStore store, IQuestionHistorySource? questions = null)
    : IRequestHandler<GetRecordVersionsQuery, RecordVersionPageDto>
{
    public async Task<RecordVersionPageDto> Handle(GetRecordVersionsQuery query, CancellationToken ct)
    {
        if (query.Kind == HistoryRules.Question)
        {
            return await HistoryRules
                .Questions(questions)
                .List(query.RecordId, query.Offset, query.Limit, ct);
        }
        TaskFilter.Page(query.Offset, query.Limit);
        var kind = HistoryRules.Kind(query.Kind);
        await using var db = await store.Open(ct);
        var rows = db
            .RecordVersions.AsNoTracking()
            .Where(row => row.UserId == store.UserId && row.Kind == kind);
        if (!string.IsNullOrEmpty(query.RecordId))
        {
            var id = HistoryRules.Record(query.RecordId);
            rows = rows.Where(row => row.RecordId == id);
        }
        var page = await rows.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.RecordVersion)
            .ThenBy(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit + 1)
            .ToArrayAsync(ct);
        var operations = page.Select(row => row.OperationId).Distinct().ToArray();
        var records = await db
            .RecordVersions.Where(row => row.UserId == store.UserId && operations.Contains(row.OperationId))
            .GroupBy(row => row.OperationId, row => row.RecordId)
            .ToDictionaryAsync(group => group.Key, group => group.Distinct().Count(), ct);
        return new(
            page.Take(query.Limit)
                .Select(row => new RecordVersionDto(
                    row.Id.ToString("D"),
                    row.Kind,
                    row.RecordId.ToString("D"),
                    row.RecordVersion,
                    row.Operation,
                    row.OperationId.ToString("D"),
                    row.Source,
                    row.CreatedUtc,
                    row.UndoneUtc != null,
                    PlanningHistory.ChangedFields(row.BeforeJson, row.AfterJson),
                    records[row.OperationId],
                    row.Agent
                ))
                .ToArray(),
            page.Length > query.Limit
        );
    }
}
