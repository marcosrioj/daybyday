using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Erasure;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Removes every task, list, checklist item, event, series, attachment (rows and stored files), history step and sync row
// of one user when that user is removed. The rows of every other user stay, whatever they hold.
internal sealed class PlanningEraser(IDbContextFactory<PlanningDbContext> factory, IObjectStore store)
    : IUserDataEraser
{
    public string Module => "planning";

    public async Task Erase(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await PlanningRows.Clear(db, userId, ct);
        await transaction.CommitAsync(ct);
        await store.DeletePrefix(AttachmentKeys.Prefix(userId), ct);
    }
}
