using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.Models;

namespace DayByDay.Automation.Business.Run.Abstractions;

internal interface IRunStore
{
    Task<bool> Enqueue(
        RoutineDefinition schedule,
        Guid id,
        DateTimeOffset atUtc,
        bool simulate,
        CancellationToken ct
    );
    Task<Ticket?> GetTicket(Guid id, CancellationToken ct);
    Task<RunState> Get(Guid id, CancellationToken ct);
    Task SetStatus(RunState run, string status, string? result, CancellationToken ct);
}
