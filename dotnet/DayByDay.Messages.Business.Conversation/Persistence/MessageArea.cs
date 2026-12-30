using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Reports and tidies the files of emails that wait to be sent, for the Admin page. Every user's rows are in scope, because the
// store holds every user's files.
internal sealed class MessageArea(
    IDbContextFactory<MessagesDbContext> factory,
    IObjectStore store,
    TimeProvider clock
) : IStorageArea
{
    // The files of an email are stored before its row, so a new one without a row is nobody's mistake yet.
    private static readonly TimeSpan New = TimeSpan.FromHours(1);

    public string Name => "messages";

    public async Task<StorageAreaReport> Report(CancellationToken ct)
    {
        var stored = await store.List(EmailParcels.Area, ct);
        return new StorageAreaReport(
            Name,
            stored.Length,
            stored.Sum(item => item.Size),
            (await Strays(stored, ct)).Length
        );
    }

    public async Task<int> Sweep(CancellationToken ct)
    {
        var strays = await Strays(await store.List(EmailParcels.Area, ct), ct);
        foreach (var item in strays)
        {
            await store.Delete(item.Key, ct);
        }
        return strays.Length;
    }

    // The files that no email names, of every user.
    private async Task<StoredObject[]> Strays(StoredObject[] stored, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var named = await db
            .Emails.IgnoreQueryFilters()
            .Where(row => row.ContentKey != null)
            .Select(row => row.ContentKey!)
            .ToHashSetAsync(StringComparer.Ordinal, ct);
        var before = clock.GetUtcNow() - New;
        return [.. stored.Where(item => item.ModifiedUtc < before && !named.Contains(item.Key))];
    }
}
