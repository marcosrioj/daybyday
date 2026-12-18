using DayByDay.Planning.Common.Persistence.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DayByDay.Planning.Common.Persistence.DbContext.Transactions;

internal sealed class PlanningTransaction(PlanningDbContext dbContext) : IPlanningTransaction
{
    public Task Join(NpgsqlTransaction transaction, CancellationToken cancellationToken) =>
        dbContext.Database.UseTransactionAsync(transaction, cancellationToken);
}
