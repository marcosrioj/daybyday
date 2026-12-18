using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Commands.UpdateRoutine;

public sealed class RoutinesUpdateRoutineCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    TimeProvider clock
) : IRequestHandler<RoutinesUpdateRoutineCommand, Guid>
{
    public async Task<Guid> Handle(RoutinesUpdateRoutineCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (command.Id != request.Id)
        {
            throw ApiErrorException.Conflict;
        }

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

        await using var tx = await transactions.Begin(ct);
        var current = await routines.Get(command.Id, ct)
            ?? throw new ApiErrorException("missing_routine", 404);
        if (current.Version != request.Version || current.Kind != request.Kind)
        {
            throw ApiErrorException.Conflict;
        }

        await routines.Update(definition, ct);
        await tx.CommitAsync(ct);
        return command.Id;
    }
}
