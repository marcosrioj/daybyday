using DayByDay.Models.Automation.Dtos.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Commands.CreateRoutine;

public sealed class RoutinesCreateRoutineCommand : IRequest<Guid>
{
    public required RoutineCreateRequestDto Request
    {
        get; init;
    }
}
