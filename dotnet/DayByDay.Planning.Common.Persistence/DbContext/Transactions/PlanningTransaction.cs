using DayByDay.Planning.Common.Persistence.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Planning.Common.Persistence.DbContext.Transactions;

internal sealed class PlanningTransaction(PlanningDbContext dbContext) : IPlanningTransaction
{
    public Task Join(IDbContextTransaction transaction, CancellationToken cancellationToken) =>
        dbContext.Database.UseTransactionAsync(
            transaction.GetDbTransaction(),
            transaction.TransactionId,
            cancellationToken
        );
}
