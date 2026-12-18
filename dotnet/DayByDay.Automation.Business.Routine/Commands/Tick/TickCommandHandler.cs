using DayByDay.Planning;
using MediatR;

namespace DayByDay.Automation;

internal sealed class TickCommandHandler(RoutineStore store, Execution engine, PlanningTransaction planning) : IRequestHandler<TickCommand, bool>
{
    public async Task<bool> Handle(TickCommand command, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        await planning.Join(tx, ct);
        await engine.Tick(store, await store.All(ct), ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
