using System.Data;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Erasure;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal sealed class BackupDatabase(
    KnowledgeDbContext knowledge,
    BackupFiles files,
    BackupConfiguration configuration,
    IObjectStore store,
    TimeProvider clock,
    MemberLimits? limits = null
)
{
    public async Task<Guid> Create(CancellationToken ct)
    {
        var settings = await configuration.Capture(ct);
        await using var tx = await knowledge.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            ct
        );
        var snapshot = await Capture(tx, settings, strict: true, ct);
        await tx.CommitAsync(ct);
        return await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", ct);
    }

    // The restore saves a safety copy of the current data first. When the user's folder is full and the user is a
    // member, the oldest archive other than the one being restored is deleted to make room. The ID of the safety copy
    // is returned. The deleted archive is not, because a write answers with one ID: the caller lists the folder again.
    public async Task<Guid> Restore(BackupSnapshot snapshot, Guid restoring, CancellationToken ct)
    {
        CheckLimits(snapshot);
        var (current, readError) = await configuration.TryCapture(ct);
        // The host gate excludes this user's API calls and sync runs. Share the user's question write lock through the
        // safety snapshot and replacement so tag associations stay consistent. Other users' writes do not wait.
        await using var tx = await knowledge.Database.BeginTransactionAsync(ct);
        await knowledge.AcquireLock(7443003, knowledge.UserScope, ct);
        // The safety copy keeps what can still be read. A file that is already lost from the store must not stop the
        // restore that would bring it back from an older archive.
        var before = await Capture(tx, current, strict: false, ct);
        var (safetyId, _) = await files.SaveSafety(before, BackupArchive.Encode(before), restoring, ct);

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
        // The stored files this user keeps once the restore is committed. Null leaves the user's files alone.
        HashSet<string>? kept = null;

        await security.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await security.Activity.ExecuteDeleteAsync(ct);
        // A backup covers one user's records. The context is scoped to that user, so other users' rows stay out of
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
            await PlanningRows.Clear(planning, knowledge.UserScope, ct);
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
                throw new ApiErrorException("invalid_backup", 422);
            }
            Rebuild(data);
            await Insert(planning, data.TaskLists, ct);
            await Insert(planning, data.Calendars, ct);
            await Insert(planning, Parents(data.Tasks), ct);
            await Insert(planning, data.TaskItems, ct);
            await Insert(planning, Series(data.Events), ct);
            // The archive carries each file's bytes. They go to the object store first, and the rows then point at them.
            await Insert(planning, await Store(data.Attachments, ct), ct);
            await Insert(planning, data.Versions, ct);
            kept = data
                .Attachments.Select(row => AttachmentKeys.For(knowledge.UserScope, row.Id))
                .ToHashSet();
        }

        // Files are outside the transaction. Minimize the time between applying settings and committing.
        try
        {
            if (target != null && current != null)
            {
                await configuration.Apply(target, current, ct);
            }
            await tx.CommitAsync(ct);
            await Forget(kept, ct);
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

    // A restore replaces what a member holds, so what the archive holds becomes what they keep. An archive that would
    // take them past a limit is refused before a safety copy is saved or anything is changed, and the owner is never
    // limited. Only what an archive carries is counted: one without planning data leaves tasks and events alone.
    private void CheckLimits(BackupSnapshot snapshot)
    {
        if (limits == null || UserRoles.IsOwner(knowledge.UserScope))
        {
            return;
        }
        if (limits.Questions > 0 && snapshot.Questions.Length > limits.Questions)
        {
            throw new ApiErrorException("question_limit", 409);
        }
        if (snapshot.Planning is not { } data)
        {
            return;
        }
        if (limits.Tasks > 0 && data.Tasks.Count(row => row.DeletedUtc == null) > limits.Tasks)
        {
            throw new ApiErrorException("task_limit", 409);
        }
        if (
            limits.Events > 0
            && data.Events.Count(row => row.DeletedUtc == null && row.SeriesId == null) > limits.Events
        )
        {
            throw new ApiErrorException("event_limit", 409);
        }
    }

    private async Task<BackupSnapshot> Capture(
        IDbContextTransaction tx,
        BackupSettings? settings,
        bool strict,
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
                await Hydrate(
                    await reader.Read(planning.Attachments.Where(row => row.UserId == user), ct),
                    strict,
                    ct
                ),
                await reader.Read(planning.RecordVersions.Where(row => row.UserId == user), ct)
            )
        );
    }

    // An archive carries the bytes of every attachment, so each stored file is read back into its row. A file that is missing
    // stops a backup, because an archive without it could not restore the record whole. The safety copy of a restore is not
    // strict: it leaves out a file that is already gone, so the restore can still replace the data.
    private async Task<AttachmentEntry[]> Hydrate(AttachmentEntry[] rows, bool strict, CancellationToken ct)
    {
        var whole = new List<AttachmentEntry>(rows.Length);
        foreach (var row in rows)
        {
            if (row.StorageKey == null)
            {
                whole.Add(row);
                continue;
            }
            var bytes = await store.Get(row.StorageKey, ct);
            if (bytes == null)
            {
                if (strict)
                {
                    throw new ApiErrorException("attachment_unavailable", 503);
                }
                continue;
            }
            whole.Add(Copy(row, null, bytes));
        }
        return [.. whole];
    }

    // The reverse: the bytes of each archived attachment are stored, and the row that is inserted keeps only their key.
    private async Task<AttachmentEntry[]> Store(AttachmentEntry[] rows, CancellationToken ct)
    {
        var stored = new AttachmentEntry[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var key = AttachmentKeys.For(knowledge.UserScope, row.Id);
            await store.Put(key, row.Content!, row.ContentType, ct);
            stored[index] = Copy(row, key, null);
        }
        return stored;
    }

    private static AttachmentEntry Copy(AttachmentEntry row, string? key, byte[]? content) =>
        new()
        {
            Id = row.Id,
            UserId = row.UserId,
            OwnerKind = row.OwnerKind,
            OwnerId = row.OwnerId,
            FileName = row.FileName,
            ContentType = row.ContentType,
            SizeBytes = row.SizeBytes,
            Sha256 = row.Sha256,
            StorageKey = key,
            Content = content,
            CreatedUtc = row.CreatedUtc,
        };

    // After a committed restore, the user's stored files that no restored row names are removed. A failure leaves them for
    // the storage check in Admin and never undoes the restore.
    private async Task Forget(HashSet<string>? kept, CancellationToken ct)
    {
        if (kept == null)
        {
            return;
        }
        try
        {
            foreach (var item in await store.List(AttachmentKeys.Prefix(knowledge.UserScope), ct))
            {
                if (!kept.Contains(item.Key))
                {
                    await store.Delete(item.Key, ct);
                }
            }
        }
        catch (ApiErrorException)
        {
            // Provider unavailable. The restore stands.
        }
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
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException error)
                when (error.InnerException is PostgresException { SqlState: "23505" })
            {
                // A row of the archive has the identity of a row that this restore does not replace, such as another
                // user's. Nothing was changed, because the whole restore is one transaction.
                throw new ApiErrorException("invalid_backup", 422);
            }
            db.ChangeTracker.Clear();
        }
    }
}
