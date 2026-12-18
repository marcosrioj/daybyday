using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.Telemetry;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.CancelRun;

internal sealed class RunsCancelRunCommandHandler(
    IAutomationTransaction transactions,
    IRunStore runs,
    IChangeLog? log = null
) : IRequestHandler<RunsCancelRunCommand, bool>
{
    public async Task<bool> Handle(RunsCancelRunCommand command, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        var run = await runs.Get(command.Id, ct);
        RunRules.RequirePending(run.Status);
        await runs.SetStatus(run, "cancelled", run.Result, ct);
        await tx.CommitAsync(ct);
        if (log != null)
        {
            await log.Record(
                "run_cancel",
                $"run={command.Id}",
                new FieldChange("Status", run.Status, "cancelled")
            );
        }
        return true;
    }
}
