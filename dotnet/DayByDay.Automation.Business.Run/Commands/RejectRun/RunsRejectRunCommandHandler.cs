using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Automation.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.RejectRun;

internal sealed class RunsRejectRunCommandHandler(IAutomationTransaction transactions, IRunStore runs)
    : IRequestHandler<RunsRejectRunCommand, bool>
{
    public async Task<bool> Handle(RunsRejectRunCommand command, CancellationToken ct)
    {
        await using var tx = await transactions.Begin(ct);
        var run = await runs.GetForUpdate(command.Id, ct);
        RunRules.RequireApproval(run.Status);
        await runs.SetStatus(command.Id, "rejected", run.Result, ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
