using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Reports, moves and tidies the attachment files for the Admin page. Every user's rows are in scope, because the store
// holds every user's files. Rows written before the object store existed keep their bytes in the database until
// Move copies each file, reads it back, compares its hash and only then points the row at the stored copy.
internal sealed class AttachmentArea(IDbContextFactory<PlanningDbContext> factory, IObjectStore store)
    : IStorageArea
{
    private const int Batch = 20;

    public string Name => "attachments";

    public async Task<StorageAreaReport> Report(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var pending = await db
            .Attachments.AsNoTracking()
            .Where(row => row.StorageKey == null)
            .GroupBy(_ => 1)
            .Select(group => new { Count = group.Count(), Bytes = group.Sum(row => row.SizeBytes) })
            .FirstOrDefaultAsync(ct);
        var stored = await store.List(AttachmentKeys.Root, ct);
        var named = await Named(db, ct);
        return new StorageAreaReport(
            Name,
            stored.Length,
            stored.Sum(item => item.Size),
            pending?.Count ?? 0,
            pending?.Bytes ?? 0,
            stored.Count(item => !named.Contains(item.Key))
        );
    }

    public async Task<int> Move(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var moved = 0;
        while (true)
        {
            var rows = await db
                .Attachments.AsNoTracking()
                .Where(row => row.StorageKey == null)
                .OrderBy(row => row.CreatedUtc)
                .ThenBy(row => row.Id)
                .Take(Batch)
                .ToArrayAsync(ct);
            if (rows.Length == 0)
            {
                return moved;
            }
            foreach (var row in rows)
            {
                var content = row.Content ?? [];
                var key = AttachmentKeys.For(row.UserId, row.Id);
                if (Convert.ToHexStringLower(SHA256.HashData(content)) != row.Sha256)
                {
                    throw new ApiErrorException("attachment_unavailable", 503);
                }
                await store.Put(key, content, row.ContentType, ct);
                var copy = await store.Get(key, ct);
                if (copy == null || !copy.AsSpan().SequenceEqual(content))
                {
                    throw new ApiErrorException("storage_unavailable", 503);
                }
                var changed = await db
                    .Attachments.Where(item => item.Id == row.Id && item.StorageKey == null)
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(item => item.StorageKey, key)
                                .SetProperty(item => item.Content, (byte[]?)null),
                        ct
                    );
                moved += changed;
            }
        }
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
        (
            await db
                .Attachments.AsNoTracking()
                .Where(row => row.StorageKey != null)
                .Select(row => row.StorageKey!)
                .ToListAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
}
