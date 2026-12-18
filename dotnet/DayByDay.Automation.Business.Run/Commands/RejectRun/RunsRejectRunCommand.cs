using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.RejectRun;

public sealed class RunsRejectRunCommand : IRequest<bool>
{
    public required Guid Id
    {
        get; init;
    }
}
