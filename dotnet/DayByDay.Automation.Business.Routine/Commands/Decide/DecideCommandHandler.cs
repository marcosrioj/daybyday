using DayByDay.Planning;
using MediatR;

namespace DayByDay.Automation;

internal sealed class DecideCommandHandler(RoutineStore store, Execution engine, PlanningTransaction planning) : IRequestHandler<DecideCommand, bool>
{
    public async Task<bool> Handle(DecideCommand command, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        await planning.Join(tx, ct);
        await engine.Act(command.Id, command.Action, await store.All(ct), ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
