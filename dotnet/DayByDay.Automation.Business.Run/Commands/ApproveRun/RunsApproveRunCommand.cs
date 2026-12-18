using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.ApproveRun;

public sealed class RunsApproveRunCommand : IRequest<bool>
{
    public required Guid Id
    {
        get; init;
    }
}
