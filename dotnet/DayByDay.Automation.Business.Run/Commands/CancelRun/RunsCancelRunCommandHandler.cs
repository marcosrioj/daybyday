using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.CancelRun;

internal sealed class RunsCancelRunCommandHandler(IAutomationTransaction transactions, IRunStore runs)
    : IRequestHandler<RunsCancelRunCommand, bool>
{
    public async Task<bool> Handle(RunsCancelRunCommand command, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        var run = await runs.GetForUpdate(command.Id, ct);
        RunRules.RequirePending(run.Status);
        await runs.SetStatus(command.Id, "cancelled", run.Result, ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
