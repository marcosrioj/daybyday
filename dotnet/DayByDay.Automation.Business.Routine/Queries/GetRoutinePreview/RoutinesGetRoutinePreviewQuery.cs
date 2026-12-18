using DayByDay.Models.Automation.Dtos.Routine;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Queries.GetRoutinePreview;

public sealed class RoutinesGetRoutinePreviewQuery : IRequest<DateTimeOffset[]>
{
    public required RoutinePreviewRequestDto Request
    {
        get; init;
    }
}
