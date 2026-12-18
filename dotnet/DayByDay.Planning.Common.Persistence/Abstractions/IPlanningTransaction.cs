using Npgsql;

namespace DayByDay.Planning.Common.Persistence.Abstractions;

public interface IPlanningTransaction
{
    Task Join(NpgsqlTransaction transaction, CancellationToken cancellationToken);
}
