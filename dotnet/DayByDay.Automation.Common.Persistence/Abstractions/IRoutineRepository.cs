using DayByDay.Automation.Common.Domain.Models;

namespace DayByDay.Automation.Common.Persistence.Abstractions;

public interface IRoutineRepository
{
    Task<int> Count(CancellationToken ct);
    Task<RoutineDefinition?> Get(Guid id, CancellationToken ct);
    Task<IReadOnlyList<RoutineDefinition>> List(CancellationToken ct);
    Task Insert(RoutineDefinition definition, CancellationToken ct);
    Task Update(RoutineDefinition definition, CancellationToken ct);
    Task Advance(RoutineDefinition schedule, CancellationToken ct);
}
