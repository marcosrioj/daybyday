using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Commands.CreateRoutine;

public sealed class RoutinesCreateRoutineCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    TimeProvider clock
) : IRequestHandler<RoutinesCreateRoutineCommand, Guid>
{
    public async Task<Guid> Handle(RoutinesCreateRoutineCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var definition = RoutineRules.Prepare(
            request.Id,
            request.Version,
            request.Kind,
            request.Name,
            request.Cron,
            request.Zone,
            request.Paused,
            clock.GetUtcNow()
        );
        if (request.Version != 0)
        {
            throw ApiErrorException.Conflict;
        }

        await using var tx = await transactions.Begin(ct);
        if (await routines.Count(ct) >= RoutineRules.MaximumCount)
        {
            throw ApiErrorException.Conflict;
        }

        await routines.Insert(definition, ct);
        await tx.CommitAsync(ct);
        return request.Id;
    }
}
