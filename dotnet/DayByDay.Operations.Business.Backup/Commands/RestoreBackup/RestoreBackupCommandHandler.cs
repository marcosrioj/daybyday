using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Erasure;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DayByDay.Operations.Business.Backup.Commands.RestoreBackup;

// The restore pauses the user it acts for and nobody else. It waits for that user's open requests and sync run to end,
// refuses that user's new ones until it finishes, and leaves every other user working.
internal sealed class RestoreBackupCommandHandler(
    BackupGate gate,
    BackupFiles files,
    BackupCapture capture,
    BackupConfiguration configuration,
    MemoryDbContext memory,
    IUserKeys keys,
    IObjectStore store,
    UserLimits limits,
    ICurrentUser user,
    IEnumerable<IUserRestoreListener> listeners,
    TimeProvider clock
) : IRequestHandler<RestoreBackupCommand, Guid>
{
    // The restore saves a safety copy of the current data first. When the user's folder is full, the
    // oldest archive other than the one being restored is deleted to make room. The ID of the safety copy
    // is returned. The deleted archive is not, because a write answers with one ID: the caller lists the folder again.
    public async Task<Guid> Handle(RestoreBackupCommand request, CancellationToken ct)
    {
        if (request.Confirmation != "RESTORE")
        {
            throw new ApiErrorException("restore_confirmation");
        }
        using var lease = await gate.BeginRestore(user.UserId, ct);
        var snapshot = await files.Load(request.Id, ct);
        RestoreRules.CheckLimits(snapshot, limits);
        var (current, readError) = await configuration.TryCapture(ct);
        var key = await keys.Get(user.UserId, ct);
        // The host gate excludes this user's API calls and sync runs. Share the user's question write lock through the
        // safety snapshot and replacement so tag associations stay consistent. Other users' writes do not wait.
        await using var tx = await memory.Database.BeginTransactionAsync(ct);
        await memory.AcquireLock(7443003, memory.UserScope, ct);
        // The safety copy keeps what can still be read. A file that is already lost from the store must not stop the
        // restore that would bring it back from an older archive.
        var before = await capture.Read(tx, key, current, strict: false, ct);
        var safetyId = await files.Save(before, BackupArchive.Encode(before), "safety", ct, archives =>
            RestoreRules.Oldest(archives, request.Id)
        );

        // Never replace settings that could not be saved. Record-only archives remain usable.
        var target = snapshot.Settings;
        if (target != null && readError != null)
        {
            throw readError;
        }

        await Replace(tx, snapshot, key, ct);

        // Settings are outside the transaction. Minimize the time between applying them and committing.
        try
        {
            if (target != null && current != null)
            {
                await configuration.Apply(target, current, ct);
            }
            await tx.CommitAsync(ct);
            await Forget(snapshot.Planning.Attachments, ct);
        }
        catch when (target != null && current != null)
        {
            if (!await configuration.TryRevert(current, target))
            {
                Console.Error.WriteLine(
                    "Backup recovery incomplete. Check the Messages and MCP access settings."
                );
            }
            throw;
        }
        return safetyId;
    }

    // A backup covers one user's records. The contexts are scoped to that user, so other users' rows stay out of the
    // archive and survive a restore.
    private async Task Replace(
        IDbContextTransaction tx,
        BackupSnapshot snapshot,
        UserKey? key,
        CancellationToken ct
    )
    {
        RestoreRules.Assign(snapshot, memory.UserScope);
        RestoreRules.Seal(snapshot, key);
        await using var security = await memory.Join<SecurityDbContext>(tx, ct);
        await using var planning = await memory.Join<PlanningDbContext>(tx, ct);

        await security.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await security.Activity.ExecuteDeleteAsync(ct);
        await memory.QuestionTags.ExecuteDeleteAsync(ct);
        await memory.Questions.ExecuteDeleteAsync(ct);
        await memory.Tags.ExecuteDeleteAsync(ct);
        await memory.QuestionVersions.ExecuteDeleteAsync(ct);
        await PlanningRows.Clear(planning, memory.UserScope, ct);
        // Work that was planned about the records above ends with them.
        foreach (var listener in listeners)
        {
            await listener.Reset(memory.UserScope, tx.GetDbTransaction(), ct);
        }

        await Insert(memory, snapshot.Questions, ct);
        await Insert(memory, snapshot.Tags, ct);
        await Insert(memory, snapshot.QuestionTags, ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId == null), ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId != null), ct);
        await Insert(memory, snapshot.QuestionVersions, ct);
        var data = snapshot.Planning;
        RestoreRules.Rebuild(data);
        await Insert(planning, Accounts(data.Accounts), ct);
        await Insert(planning, data.TaskLists, ct);
        await Insert(planning, data.Calendars, ct);
        await Insert(planning, RestoreRules.Parents(data.Tasks), ct);
        await Insert(planning, data.TaskItems, ct);
        await Insert(planning, RestoreRules.Series(data.Events), ct);
        // The archive carries each file's bytes. They go to the object store first, and the rows then point at them.
        await Insert(planning, await Store(data.Attachments, ct), ct);
        await Insert(planning, data.Versions, ct);
    }

    // The bytes of each archived attachment are stored, and its row keeps only their key.
    private async Task<AttachmentEntry[]> Store(AttachmentBackup[] files, CancellationToken ct)
    {
        var rows = new AttachmentEntry[files.Length];
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            var key = AttachmentKeys.For(memory.UserScope, file.Id);
            await store.Put(key, file.Content, file.ContentType, ct);
            rows[index] = new AttachmentEntry
            {
                Id = file.Id,
                UserId = memory.UserScope,
                OwnerKind = file.OwnerKind,
                OwnerId = file.OwnerId,
                FileName = file.FileName,
                ContentType = file.ContentType,
                SizeBytes = file.Content.Length,
                Sha256 = file.Sha256,
                StorageKey = key,
                CreatedUtc = file.CreatedUtc,
            };
        }
        return rows;
    }

    // The next sync compares these with the connected account and matches the records again when it is another one.
    private IEnumerable<SyncCursorEntry> Accounts(LinkedAccountBackup[] accounts) =>
        accounts.Select(row => new SyncCursorEntry
        {
            UserId = memory.UserScope,
            Provider = row.Provider,
            Name = SyncCursorEntry.Account,
            Value = row.Account,
            UpdatedUtc = clock.GetUtcNow(),
        });

    // After a committed restore, the user's stored files that no restored row names are removed. A failure leaves them for
    // the storage check in Admin and never undoes the restore.
    private async Task Forget(AttachmentBackup[] restored, CancellationToken ct)
    {
        var kept = restored.Select(row => AttachmentKeys.For(memory.UserScope, row.Id)).ToHashSet();
        try
        {
            foreach (var item in await store.List(AttachmentKeys.Prefix(memory.UserScope), ct))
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
