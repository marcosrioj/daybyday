using System.Data;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal sealed class BackupDatabase(
    KnowledgeDbContext knowledge,
    BackupFiles files,
    BackupConfiguration configuration,
    TimeProvider clock
)
{
    public async Task<Guid> Create(CancellationToken ct)
    {
        var settings = await configuration.Capture(ct);
        await using var tx = await knowledge.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            ct
        );
        var snapshot = await Capture(tx, settings, ct);
        await tx.CommitAsync(ct);
        return await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", ct);
    }

    public async Task<Guid> Restore(BackupSnapshot snapshot, CancellationToken ct)
    {
        var (current, readError) = await configuration.TryCapture(ct);
        // The host gate excludes API calls. Share the question write lock through the safety
        // snapshot and replacement so tag associations stay consistent.
        await using var tx = await knowledge.Database.BeginTransactionAsync(ct);
        await knowledge.AcquireLock(7443003, ct);
        var before = await Capture(tx, current, ct);
        var safetyId = await files.Save(before, BackupArchive.Encode(before), "safety", ct);

        // Never replace settings that could not be saved. Record-only archives remain usable.
        var target = snapshot.Settings;
        if (target != null && readError != null)
        {
            throw readError;
        }

        // The archive format carries no user ID. Every restored row belongs to the user whose backup this is.
        foreach (var row in snapshot.Questions)
        {
            row.UserId = knowledge.UserScope;
        }
        foreach (var row in snapshot.Tags)
        {
            row.UserId = knowledge.UserScope;
        }
        foreach (var row in snapshot.QuestionVersions ?? [])
        {
            row.UserId = knowledge.UserScope;
        }
        foreach (var row in snapshot.Activity)
        {
            row.UserId = knowledge.UserScope;
        }
        await using var security = await Join<SecurityDbContext>(tx, ct);
        await using var planning = await Join<PlanningDbContext>(tx, ct);

        await security.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await security.Activity.ExecuteDeleteAsync(ct);
        // A backup covers the owner's records. The context is scoped to the owner, so other users' rows stay out of
        // the archive and survive a restore.
        await knowledge.QuestionTags.ExecuteDeleteAsync(ct);
        await knowledge.Questions.ExecuteDeleteAsync(ct);
        await knowledge.Tags.ExecuteDeleteAsync(ct);
        // Only an archive that carries them replaces history and planning data. Older archives leave both alone.
        if (snapshot.QuestionVersions != null)
        {
            await knowledge.QuestionVersions.ExecuteDeleteAsync(ct);
        }
        if (snapshot.Planning != null)
        {
            await ClearPlanning(planning, knowledge.UserScope, ct);
        }

        await Insert(knowledge, snapshot.Questions, ct);
        await Insert(knowledge, snapshot.Tags, ct);
        await Insert(knowledge, snapshot.QuestionTags, ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId == null), ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId != null), ct);
        if (snapshot.QuestionVersions != null)
        {
            await Insert(knowledge, snapshot.QuestionVersions, ct);
        }
        if (snapshot.Planning is { } data)
        {
            // Planning rows name their user, so an archive of someone else's planning cannot be restored here.
            if (
                data.TaskLists.Any(row => row.UserId != knowledge.UserScope)
                || data.Calendars.Any(row => row.UserId != knowledge.UserScope)
                || data.Tasks.Any(row => row.UserId != knowledge.UserScope)
                || data.Events.Any(row => row.UserId != knowledge.UserScope)
            )
            {
                throw new DayByDay.Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException(
                    "invalid_backup",
                    422
                );
            }
            Rebuild(data);
            await Insert(planning, data.TaskLists, ct);
            await Insert(planning, data.Calendars, ct);
            await Insert(planning, Parents(data.Tasks), ct);
            await Insert(planning, data.TaskItems, ct);
            await Insert(planning, Series(data.Events), ct);
            await Insert(planning, data.Attachments, ct);
            await Insert(planning, data.Versions, ct);
        }

        // Files are outside the transaction. Minimize the time between applying settings and committing.
        try
        {
            if (target != null && current != null)
            {
                await configuration.Apply(target, current, ct);
            }
            await tx.CommitAsync(ct);
        }
        catch when (target != null && current != null)
        {
            if (!await configuration.TryRevert(current, target))
            {
                Console.Error.WriteLine("Backup recovery incomplete. Check Mail and OpenAI settings.");
            }
            throw;
        }
        return safetyId;
    }

    private async Task<BackupSnapshot> Capture(
        IDbContextTransaction tx,
        BackupSettings? settings,
        CancellationToken ct
    )
    {
        await using var security = await Join<SecurityDbContext>(tx, ct);
        await using var planning = await Join<PlanningDbContext>(tx, ct);
        // Planning rows have no query filter, so the backup names its user. A backup covers one user's records.
        var user = knowledge.UserScope;
        var reader = new SnapshotReader();
        return new BackupSnapshot(
            clock.GetUtcNow(),
            await reader.Read(security.Activity, ct),
            await reader.Read(knowledge.Questions, ct),
            await reader.Read(knowledge.Tags, ct),
            await reader.Read(knowledge.QuestionTags, ct),
            settings,
            await reader.Read(knowledge.QuestionVersions, ct),
            new PlanningBackup(
                await reader.Read(planning.TaskLists.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Calendars.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Tasks.Where(row => row.UserId == user), ct),
                await reader.Read(planning.TaskItems.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Events.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Attachments.Where(row => row.UserId == user), ct),
                await reader.Read(planning.RecordVersions.Where(row => row.UserId == user), ct)
            )
        );
    }

    // Google keeps this many characters of a description. A longer local text was pushed shortened.
    private const int GoogleDescription = 8192;

    // The sync queue, its cursors and its watch channels are never archived, so a restore starts them again. Every
    // record that matched Google now waits to be compared with it, because the stored etags may be stale. A record
    // with an edit that was never pushed keeps that edit and is compared by its etag on the next pull. A conflict
    // loses its stored Google copy, so it goes back to waiting to be pushed and is detected again.
    internal static void Rebuild(PlanningBackup data)
    {
        static string State(string? googleId, string state) =>
            googleId == null ? state
            : state == "synced" ? "pending_pull"
            : state == "conflict" ? "pending_push"
            : state;
        foreach (var row in data.TaskLists)
        {
            row.SyncState = State(row.GoogleId, row.SyncState);
        }
        foreach (var row in data.Calendars)
        {
            row.SyncState = State(row.GoogleId, row.SyncState);
        }
        foreach (var row in data.Tasks)
        {
            row.SyncState = State(row.GoogleId, row.SyncState);
            row.PushTruncated = row.GoogleId != null && row.Description.Length > GoogleDescription;
        }
        foreach (var row in data.Events)
        {
            row.SyncState = State(row.GoogleId, row.SyncState);
            row.PushTruncated = row.GoogleId != null && row.Description.Length > GoogleDescription;
        }
    }

    private static async Task ClearPlanning(PlanningDbContext planning, Guid user, CancellationToken ct)
    {
        await planning.SyncQueue.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.SyncCursors.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.SyncChannels.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.RecordVersions.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Attachments.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.TaskItems.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Tasks.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Events.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.Calendars.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
        await planning.TaskLists.Where(row => row.UserId == user).ExecuteDeleteAsync(ct);
    }

    // A subtask is written after its parent and an exception after its series, whatever the batch size.
    private static IEnumerable<TaskEntry> Parents(TaskEntry[] tasks)
    {
        var byId = tasks.ToDictionary(row => row.Id);
        int Depth(TaskEntry row)
        {
            var depth = 0;
            for (
                var at = row;
                at.ParentId is { } parent && byId.TryGetValue(parent, out var next) && depth <= tasks.Length;
                at = next
            )
            {
                depth++;
            }
            return depth;
        }
        return tasks.OrderBy(Depth);
    }

    private static IEnumerable<EventEntry> Series(EventEntry[] events) =>
        events.Where(row => row.SeriesId == null).Concat(events.Where(row => row.SeriesId != null));

    // Both models share one physical connection and transaction.
    private async Task<T> Join<T>(IDbContextTransaction tx, CancellationToken ct)
        where T : ModuleDbContext, IModuleContext<T>
    {
        var context = ModuleDbContext.Create<T>(knowledge.Database.GetDbConnection());
        try
        {
            await context.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
            if (context is SecurityDbContext security)
            {
                // The same owner scope as the knowledge context this backup runs in.
                security.UserScope = knowledge.UserScope;
            }
            return context;
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }

    private static async Task Insert<T>(ModuleDbContext db, IEnumerable<T> entries, CancellationToken ct)
        where T : class
    {
        foreach (var batch in entries.Chunk(256))
        {
            db.Set<T>().AddRange(batch);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
