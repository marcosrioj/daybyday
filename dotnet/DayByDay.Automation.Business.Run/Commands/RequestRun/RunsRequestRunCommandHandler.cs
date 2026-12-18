using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.RequestRun;

internal sealed class RunsRequestRunCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    IRunStore runs,
    TimeProvider clock
) : IRequestHandler<RunsRequestRunCommand, Guid>
{
    public async Task<Guid> Handle(RunsRequestRunCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.Id == Guid.Empty)
        {
            throw new ApiErrorException("invalid_id");
        }

        await using var tx = await transactions.Begin(ct);
        var schedule = await routines.Get(command.RoutineId, ct)
            ?? throw new ApiErrorException("missing_routine", 404);
        if (!await runs.Enqueue(schedule, request.Id, clock.GetUtcNow(), request.Simulate, ct))
        {
            // Accept a retry only when its original authenticated intent matches this request.
            var previous = await runs.GetTicket(request.Id, ct);
            if (
                previous == null
                || previous.RoutineId != schedule.Id
                || previous.Simulate != request.Simulate
                || previous.Version != schedule.Version
            )
            {
                throw ApiErrorException.Conflict;
            }
        }
        await tx.CommitAsync(ct);
        return request.Id;
    }
}
