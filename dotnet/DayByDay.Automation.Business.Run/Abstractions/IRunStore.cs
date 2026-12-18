using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.Models;

namespace DayByDay.Automation.Business.Run.Abstractions;

internal interface IRunStore
{
    Task<bool> Enqueue(Schedule schedule, Guid id, DateTimeOffset atUtc, bool simulate, CancellationToken ct);
    Task<Ticket?> GetTicket(Guid id, CancellationToken ct);
    Task<RunState> GetForUpdate(Guid id, CancellationToken ct);
    Task SetStatus(Guid id, string status, Outcome? result, CancellationToken ct);
}
