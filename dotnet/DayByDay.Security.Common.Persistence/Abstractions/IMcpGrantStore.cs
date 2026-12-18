using DayByDay.Security.Common.Persistence.Models;

namespace DayByDay.Security.Common.Persistence.Abstractions;

public interface IMcpGrantStore
{
    Task<(byte[]? Original, Grant? Grant)> Read(CancellationToken ct);
    Task Save(byte[]? original, Grant? grant, CancellationToken ct);
    Task<Grant> CheckBearer(string header, CancellationToken ct);
}
