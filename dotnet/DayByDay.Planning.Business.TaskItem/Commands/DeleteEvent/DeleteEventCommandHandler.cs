using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteEvent;

// Deletes an event, a series with every date of it, or one date of a series.
internal sealed class DeleteEventCommandHandler(
    EventStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<DeleteEventCommand, bool>
{
    public async Task<bool> Handle(DeleteEventCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        if (await Gone(db, command.Id, ct))
        {
            return true;
        }
        var target = await store.Resolve(db, command.Id, true, ct);
        if (target.Etag != command.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var stored = target.IsSeries ? target.Series : target.Stored;
        var row = stored ?? store.Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
        if (row.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var fields = EventFields.Of(row);
        var before = stored == null ? null : EventStore.Snapshot(row);
        if (target.IsSeries)
        {
            await store.DropExceptions(db, row, now, operationId, ct);
        }
        if (target.IsSeries || target.Series == null)
        {
            row.DeletedUtc = now;
        }
        else
        {
            // One occurrence is cancelled. Its exception row stays so the series does not produce it again.
            row.Cancelled = true;
        }
        if (before != null)
        {
            row.Version++;
            row.UpdatedUtc = now;
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
        }
        store.Record(db, row, "delete", operationId, before, now);
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.Record("event_delete", EventStore.LogTarget(row), fields.Changes(null));
        }
        return true;
    }

    // Whether an earlier item of the same batch deleted this event, as an occurrence goes with its series.
    private async Task<bool> Gone(PlanningDbContext db, string id, CancellationToken ct)
    {
        var occurrence = EventRules.TryOccurrence(id, out var key, out var startUtc, out var startDate);
        return ops.Current is { } batch
            && (occurrence || Guid.TryParse(id, out key))
            && await db.RecordVersions.AnyAsync(
                step =>
                    step.UserId == store.UserId
                    && step.OperationId == batch
                    && step.Operation == "delete"
                    && (
                        step.RecordId == key
                        || db.Events.Any(row =>
                            row.Id == step.RecordId
                            && row.SeriesId == key
                            && row.OriginalStartUtc == startUtc
                            && row.OriginalStartDate == startDate
                        )
                    ),
                ct
            );
    }
}
