using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.CancelRun;

public sealed class RunsCancelRunCommand : IRequest<bool>
{
    public required Guid Id
    {
        get; init;
    }
}
