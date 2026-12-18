using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Planning.Common.Persistence.Abstractions;

public interface IPlanningTransaction
{
    Task Join(IDbContextTransaction transaction, CancellationToken cancellationToken);
}
