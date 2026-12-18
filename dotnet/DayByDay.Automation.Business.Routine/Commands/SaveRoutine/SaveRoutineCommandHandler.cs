using DayByDay.Security;
using MediatR;

namespace DayByDay.Automation;

internal sealed class SaveRoutineCommandHandler(RoutineStore store) : IRequestHandler<SaveRoutineCommand, Guid>
{
    public async Task<Guid> Handle(SaveRoutineCommand command, CancellationToken ct)
    {
        var r = command.Value;
        var schedule = store.Prepare(r);
        await using var tx = await store.Begin(ct);
        var rows = await store.All(ct);
        if (command.Create ? (rows.Count >= 64 || r.Version != 0) : !rows.Any(x => x.Id == r.Id && x.Version == r.Version && x.Kind == r.Kind))
            throw ApiErrorException.Conflict;
        await store.Store(schedule, command.Create, ct);
        await tx.CommitAsync(ct);
        return r.Id;
    }
}
