using System.Data.Common;

namespace DayByDay.Security.Common.Domain;

// Each module with pending work about the records of a user registers one. A restore replaces those records and runs every
// listener in the same transaction, so nothing that was planned for the earlier records happens afterwards.
public interface IUserRestoreListener
{
    string Module { get; }

    Task Reset(Guid userId, DbTransaction transaction, CancellationToken ct);
}
