using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetEventCompletion;

// Completes or reopens one event, or one date of a series, which is stored as an exception from then on.
internal sealed class SetEventCompletionCommandHandler(
    EventStore store,
    OperationContext ops,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<SetEventCompletionCommand, string>
{
    public async Task<string> Handle(SetEventCompletionCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        var target = await store.Resolve(db, command.Id, true, ct);
        if (target.Etag != request.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        if (target.IsSeries)
        {
            throw EventRules.Invalid("id", "Complete one occurrence, not the whole series.");
        }
        var now = clock.GetUtcNow();
        var operationId = ops.Next();
        var row = target.Stored ?? store.Materialize(db, target.Series!, target.KeyUtc, target.KeyDate, now);
        if (row.ReadOnly)
        {
            throw new ApiErrorException("event_read_only");
        }
        var before = target.Stored == null ? null : EventStore.Snapshot(row);
        var was = row.Completed;
        row.Completed = request.Completed;
        row.UpdatedUtc = now;
        if (before == null)
        {
            store.Record(db, row, "create", operationId, null, now);
        }
        else
        {
            row.Version++;
            row.SyncState = SyncStates.AfterLocalEdit(row.ExternalEtag, row.SyncState);
            store.Record(db, row, request.Completed ? "complete" : "reopen", operationId, before, now);
        }
        await PlanningWrites.Save(db, ct);
        if (log != null)
        {
            await log.Record(
                "event_completion",
                EventStore.LogTarget(row),
                new FieldChange(
                    "Status",
                    was ? "Completed" : "Open",
                    request.Completed ? "Completed" : "Open"
                )
            );
        }
        return EventStore.IdOf(row);
    }
}
