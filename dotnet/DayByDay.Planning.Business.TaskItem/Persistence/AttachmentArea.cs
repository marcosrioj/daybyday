using DayByDay.Common.Infrastructure.Storage;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Reports and tidies the attachment files for the Admin page. Every user's rows are in scope, because the store holds
// every user's files.
internal sealed class AttachmentArea(IDbContextFactory<PlanningDbContext> factory, IObjectStore store)
    : IStorageArea
{
    public string Name => "attachments";

    public async Task<StorageAreaReport> Report(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var stored = await store.List(AttachmentKeys.Root, ct);
        var named = await Named(db, ct);
        return new StorageAreaReport(
            Name,
            stored.Length,
            stored.Sum(item => item.Size),
            stored.Count(item => !named.Contains(item.Key))
        );
    }

    public async Task<int> Sweep(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var named = await Named(db, ct);
        var removed = 0;
        foreach (var item in await store.List(AttachmentKeys.Root, ct))
        {
            if (!named.Contains(item.Key))
            {
                await store.Delete(item.Key, ct);
                removed++;
            }
        }
        return removed;
    }

    private static async Task<HashSet<string>> Named(PlanningDbContext db, CancellationToken ct) =>
        (await db.Attachments.AsNoTracking().Select(row => row.StorageKey).ToListAsync(ct)).ToHashSet(
            StringComparer.Ordinal
        );
}
