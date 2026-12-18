using DayByDay.Models.Automation.Dtos.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Commands.UpdateRoutine;

public sealed class RoutinesUpdateRoutineCommand : IRequest<Guid>
{
    public required Guid Id
    {
        get; init;
    }
    public required RoutineUpdateRequestDto Request
    {
        get; init;
    }
}
