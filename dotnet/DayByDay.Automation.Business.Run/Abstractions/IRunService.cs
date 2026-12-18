using DayByDay.Models.Automation.Dtos.Run;

namespace DayByDay.Automation.Business.Run.Abstractions;

public interface IRunService
{
    Task<RunDto[]> GetAll(CancellationToken ct);
    Task<Guid> Request(Guid routineId, RunRequestDto request, CancellationToken ct);
    Task<bool> Approve(Guid id, CancellationToken ct);
    Task<bool> Reject(Guid id, CancellationToken ct);
    Task<bool> Cancel(Guid id, CancellationToken ct);
}
