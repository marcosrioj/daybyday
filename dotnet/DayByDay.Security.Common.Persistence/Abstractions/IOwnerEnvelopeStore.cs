using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Models;

namespace DayByDay.Security.Common.Persistence.Abstractions;

public interface IOwnerEnvelopeStore
{
    Task<bool> Exists(CancellationToken ct);
    Task<(byte[] Original, Envelope Owner)> Read(CancellationToken ct);
    Task<bool> TryInsert(Envelope owner, Grant initialGrant, CancellationToken ct);
    Task<bool> TryReplace(byte[] original, Envelope updated, CancellationToken ct);
}
