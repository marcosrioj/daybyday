using DayByDay.Security.Common.Persistence.Models;

namespace DayByDay.Security.Common.Persistence.Abstractions;

public interface IMuseGrantStore
{
    Task<Grant?> Current(CancellationToken ct);
    Task Save(Grant grant, CancellationToken ct);
    Task CheckBearer(string header, CancellationToken ct);
}
