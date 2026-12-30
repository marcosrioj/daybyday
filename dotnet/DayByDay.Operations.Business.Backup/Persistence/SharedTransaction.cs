using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Operations.Business.Backup.Persistence;

// The records of a user are in three models. A backup and a restore use them in one transaction.
internal static class SharedTransaction
{
    // Both models share one physical connection and transaction.
    public static async Task<T> Join<T>(
        this MemoryDbContext memory,
        IDbContextTransaction tx,
        CancellationToken ct
    )
        where T : ModuleDbContext, IModuleContext<T>
    {
        var context = ModuleDbContext.Create<T>(memory.Database.GetDbConnection());
        try
        {
            await context.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
            if (context is SecurityDbContext security)
            {
                // The same user scope as the memory context this backup runs in.
                security.UserScope = memory.UserScope;
            }
            return context;
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }
}
