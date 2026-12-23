using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncConflicts;

internal sealed class GetSyncConflictsQueryHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user
) : IRequestHandler<GetSyncConflictsQuery, SyncConflictPageDto>
{
    private Guid UserId => user.UserId;

    public async Task<SyncConflictPageDto> Handle(GetSyncConflictsQuery query, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entries = await db
            .SyncQueue.AsNoTracking()
            .Where(row => row.UserId == UserId && row.State == SyncQueueEntry.Conflict)
            .OrderBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var result = new List<SyncConflictDto>();
        foreach (var entry in entries)
        {
            string? title = null;
            string? local = null;
            if (entry.Kind == SyncQueues.Task)
            {
                var row = await db
                    .Tasks.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local = row == null ? null : TaskStore.Snapshot(row, []);
            }
            else if (entry.Kind == SyncQueues.Event)
            {
                var row = await db
                    .Events.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local = row == null ? null : EventStore.Snapshot(row);
            }
            else if (entry.Kind == SyncQueues.List)
            {
                var row = await db
                    .TaskLists.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == entry.RecordId, ct);
                title = row?.Title;
                local =
                    row == null
                        ? null
                        : PlanningJson.Write(new { title = row.Title, deleted = row.DeletedUtc != null });
            }
            if (title == null)
            {
                continue;
            }
            result.Add(
                new(
                    entry.Kind,
                    entry.RecordId.ToString("D"),
                    title,
                    entry.LastError ?? SyncQueues.BothSides,
                    entry.Provider,
                    entry.UpdatedUtc,
                    Element(local),
                    Element(entry.RemoteJson)
                )
            );
        }
        return new(result.ToArray());
    }

    private static JsonElement? Element(string? json) =>
        json == null ? null : JsonDocument.Parse(json).RootElement.Clone();
}
