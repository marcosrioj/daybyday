using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Automation.Common.Persistence.Transactions;

internal sealed class AutomationTransaction(AutomationDbContext db) : IAutomationTransaction
{
    public async Task<IDbContextTransaction> Begin(CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Every schedule change, queue claim and decision holds this lock until commit or rollback.
            await db.AcquireLock(7443002, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
