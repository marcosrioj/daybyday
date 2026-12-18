using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.ApproveRun;

internal sealed class RunsApproveRunCommandHandler(
    IAutomationTransaction transactions,
    IRoutineRepository routines,
    IRunStore runs,
    IPlanningTransaction planningTransaction,
    ITaskItemService planning,
    TimeProvider clock
) : IRequestHandler<RunsApproveRunCommand, bool>
{
    public async Task<bool> Handle(RunsApproveRunCommand command, CancellationToken ct)
    {
        if (!LocalTaskFixture.Enabled)
        {
            // A proposal signed for a retired local task never authorizes a Google write.
            throw ApiErrorException.Conflict;
        }
        await using var tx = await transactions.Begin(ct);
        await planningTransaction.Join(tx, ct);
        var run = await runs.Get(command.Id, ct);
        RunRules.RequireApproval(run.Status);
        var ticket = run.Ticket;
        var proposal = run.Result ?? throw ApiErrorException.Conflict;
        var schedule = await routines.Get(ticket.RoutineId, ct);
        RunRules.ValidateApproval(
            ticket.Kind,
            ticket.Simulate,
            ticket.Version,
            schedule?.Version,
            proposal.ExpiresUtc,
            clock.GetUtcNow()
        );

        foreach (var item in proposal.Changes)
        {
            await planning.Update(item.Id, item, ct);
        }

        await runs.SetStatus(run, "completed", proposal, ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
