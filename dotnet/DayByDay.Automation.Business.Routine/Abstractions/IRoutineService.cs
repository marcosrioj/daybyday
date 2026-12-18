using DayByDay.Models.Automation.Dtos.Routine;

namespace DayByDay.Automation.Business.Routine.Abstractions;

public interface IRoutineService
{
    Task<RoutineDto[]> GetAll(CancellationToken ct);
    Task<DateTimeOffset[]> Preview(RoutinePreviewRequestDto request, CancellationToken ct);
    Task<Guid> Create(RoutineCreateRequestDto request, CancellationToken ct);
    Task<Guid> Update(Guid id, RoutineUpdateRequestDto request, CancellationToken ct);
}
