using Npgsql;
namespace DayByDay.Planning;

public sealed class PlanningTransaction(PlanningDb db)
{
    public Task Join(NpgsqlTransaction tx, CancellationToken ct) => db.Database.UseTransactionAsync(tx, ct);
}
