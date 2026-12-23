using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.LinkProviderRecords;

// Runs before a pull. A local record with no link that matches a remote record no local record uses is linked to it, so
// neither a restore of an older backup nor a lost answer creates a second copy. The remote copy then replaces the local
// fields on the pull, and the local copy stays in the record history.
internal sealed class LinkProviderRecordsCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<LinkProviderRecordsCommand, bool>
{
    private Guid UserId => user.UserId;

    public async Task<bool> Handle(LinkProviderRecordsCommand command, CancellationToken ct)
    {
        var (provider, data, links) = command;
        var switched = await MatchAccount(provider, ct);
        if (links)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await Lists(db, provider, data, ct);
            await db.SaveChangesAsync(ct);
            await Tasks(db, provider, data, ct);
            await Events(db, provider, data, ct);
            await db.SaveChangesAsync(ct);
        }
        return switched;
    }

    // The links belong to one account. When the user connects another account of the same provider, its IDs mean nothing
    // there, so every record becomes a local one again. The run then links what matches and creates the rest.
    private async Task<bool> MatchAccount(IPlanningProvider provider, CancellationToken ct)
    {
        var account = provider.Account ?? "";
        await using var db = await factory.CreateDbContextAsync(ct);
        var known = await db
            .SyncCursors.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.Name == SyncCursors.Account
            )
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);
        if (known == account)
        {
            return false;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (known != null)
        {
            await SyncLinks.Remove(db, UserId, provider.Id, ct);
        }
        await SyncCursors.Put(db, UserId, provider.Id, SyncCursors.Account, account, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return known != null;
    }

    private async Task Lists(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        CancellationToken ct
    )
    {
        var rows = await db
            .TaskLists.Where(row =>
                row.UserId == UserId
                && row.ExternalId == null
                && row.DeletedUtc == null
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var held = (
            await db
                .TaskLists.Where(row =>
                    row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null
                )
                .Select(row => row.ExternalId!)
                .ToArrayAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
        var free = data.Lists.Where(item => !held.Contains(item.Id)).ToList();
        foreach (var row in rows)
        {
            var match = free.FirstOrDefault(item =>
                string.Equals(item.Title, row.Title, StringComparison.OrdinalIgnoreCase)
            );
            if (match != null)
            {
                free.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.SyncState = SyncStates.PendingPull;
            }
        }
    }

    private async Task Tasks(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        CancellationToken ct
    )
    {
        var lists = await db
            .TaskLists.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.ExternalId != null
            )
            .ToDictionaryAsync(row => row.Id, row => row.ExternalId!, ct);
        var linked = await db
            .Tasks.Where(row =>
                row.UserId == UserId && row.Provider == provider.Id && row.ExternalEtag != null
            )
            .ToDictionaryAsync(row => row.Id, row => row.ExternalId!, ct);
        var held = linked.Values.ToHashSet(StringComparer.Ordinal);
        var free = data.Tasks.Where(item => !item.ReadOnly && !held.Contains(item.Id)).ToList();
        // A task before its subtasks, so a subtask finds the external ID of its parent.
        var rows = await db
            .Tasks.Where(row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.ParentId != null)
            .ThenBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        foreach (var row in rows)
        {
            if (Match(row) is { } match)
            {
                free.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.ExternalEtag = "";
                row.SyncState = SyncStates.PendingPull;
                linked[row.Id] = match.Id;
            }
        }

        TaskDto? Match(TaskEntry row)
        {
            // A task made from the provider's own copy already names it.
            if (row.Provider == provider.Id && free.Find(item => item.Id == row.ExternalId) is { } named)
            {
                return named;
            }
            string? parent = null;
            if (
                !lists.TryGetValue(row.ListId, out var list)
                || (row.ParentId is { } id && !linked.TryGetValue(id, out parent))
            )
            {
                return null;
            }
            return free.Find(item =>
                item.ListId == list
                && item.ParentId == parent
                && item.Title == row.Title
                && item.DueDate == row.DueDate
            );
        }
    }

    private async Task Events(
        PlanningDbContext db,
        IPlanningProvider provider,
        ImportData data,
        CancellationToken ct
    )
    {
        var held = (
            await db
                .Events.Where(row =>
                    row.UserId == UserId && row.Provider == provider.Id && row.ExternalEtag != null
                )
                .Select(row => row.ExternalId!)
                .ToArrayAsync(ct)
        ).ToHashSet(StringComparer.Ordinal);
        var free = data
            .Events.Where(item => !item.Cancelled && item.SeriesId == null && !held.Contains(item.Id))
            .ToList();
        var rows = await db
            .Events.Where(row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.SeriesId == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .ToArrayAsync(ct);
        foreach (var row in rows)
        {
            if (Match(row) is { } match)
            {
                free.Remove(match);
                row.Provider = provider.Id;
                row.ExternalId = match.Id;
                row.ExternalEtag = "";
                row.SyncState = SyncStates.PendingPull;
            }
        }

        // An event made from the provider's own copy already names it. A provider may also keep the ID this app sent, so
        // a lost answer is found by that ID. An email and the provider's own copy of an invitation or booking describe
        // one event in other words, and the email may give no end.
        RemoteEvent? Match(EventEntry row) =>
            free.Find(item =>
                item.Id == row.Id.ToString("N") || (row.Provider == provider.Id && item.Id == row.ExternalId)
            )
            ?? free.Find(item => item.Title == row.Title && SameStart(item, row) && SameEnd(item, row))
            ?? (
                row.Source == WriteSource.Mail
                    ? free.Find(item =>
                        SameStart(item, row) && TitleMatch.Score(item.Title, row.Title) >= TitleMatch.Close
                    )
                    : null
            );
    }

    private static bool SameStart(RemoteEvent item, EventEntry row) =>
        row.StartUtc != null ? item.Start?.Utc == row.StartUtc : item.Start?.Date == row.StartDate;

    private static bool SameEnd(RemoteEvent item, EventEntry row) =>
        row.StartUtc != null ? item.End?.Utc == row.EndUtc : item.End?.Date == row.EndDate;
}
