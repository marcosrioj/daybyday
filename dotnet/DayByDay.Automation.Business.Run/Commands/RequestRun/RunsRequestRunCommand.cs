using DayByDay.Models.Automation.Dtos.Run;
using MediatR;

namespace DayByDay.Automation.Business.Run.Commands.RequestRun;

public sealed class RunsRequestRunCommand : IRequest<Guid>
{
    public required Guid RoutineId
    {
        get; init;
    }
    public required RunRequestDto Request
    {
        get; init;
    }
}
