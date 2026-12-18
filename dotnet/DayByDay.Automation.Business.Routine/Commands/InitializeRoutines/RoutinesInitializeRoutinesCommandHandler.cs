using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Commands.InitializeRoutines;

public sealed class RoutinesInitializeRoutinesCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    TimeProvider clock
) : IRequestHandler<RoutinesInitializeRoutinesCommand, bool>
{
    private static readonly (string Kind, string Name, string Cron)[] Templates =
    [
        ("plan", "Plan my day", "0 8 * * *"),
        ("review", "Review overdue tasks", "0 17 * * 1-5"),
        ("weekly", "Weekly review", "0 16 * * 5"),
    ];

    public async Task<bool> Handle(RoutinesInitializeRoutinesCommand request, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        if (await routines.Count(ct) != 0)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        foreach (var (kind, name, cron) in Templates)
        {
            var definition = RoutineRules.Prepare(
                Guid.NewGuid(),
                0,
                kind,
                name,
                cron,
                "America/Vancouver",
                true,
                now
            );
            await routines.Insert(definition, ct);
        }
        await tx.CommitAsync(ct);
        return true;
    }
}
