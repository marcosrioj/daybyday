using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Operations.Business.Backup.Persistence;

// Reads what a backup holds of one user, in the caller's transaction. A backup and the safety copy of a restore share it.
// The rows are opened with the key of the user, so an archive can be restored after that key changed and on another
// installation. The archive itself is encrypted before it is stored.
internal sealed class BackupCapture(KnowledgeDbContext knowledge, IObjectStore store, TimeProvider clock)
{
    public async Task<BackupSnapshot> Read(
        IDbContextTransaction tx,
        UserKey? key,
        BackupSettings? settings,
        bool strict,
        CancellationToken ct
    )
    {
        await using var security = await knowledge.Join<SecurityDbContext>(tx, ct);
        await using var planning = await knowledge.Join<PlanningDbContext>(tx, ct);
        // Planning rows have no query filter, so the backup names its user. A backup covers one user's records.
        var user = knowledge.UserScope;
        var reader = new SnapshotReader();
        return new BackupSnapshot(
            clock.GetUtcNow(),
            await reader.Read(security.Activity, ct, row => key.Open(row)),
            await reader.Read(knowledge.Questions, ct, row => key.Open(row)),
            await reader.Read(knowledge.Tags, ct),
            await reader.Read(knowledge.QuestionTags, ct),
            await reader.Read(knowledge.QuestionVersions, ct, row => key.Open(row)),
            new PlanningBackup(
                await planning
                    .SyncCursors.AsNoTracking()
                    .Where(row => row.UserId == user && row.Name == SyncCursorEntry.Account)
                    .OrderBy(row => row.Provider)
                    .Select(row => new LinkedAccountBackup(row.Provider, row.Value))
                    .ToArrayAsync(ct),
                await reader.Read(planning.TaskLists.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Calendars.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Tasks.Where(row => row.UserId == user), ct),
                await reader.Read(planning.TaskItems.Where(row => row.UserId == user), ct),
                await reader.Read(planning.Events.Where(row => row.UserId == user), ct),
                await Hydrate(planning, reader, strict, ct),
                await reader.Read(planning.RecordVersions.Where(row => row.UserId == user), ct)
            ),
            settings
        );
    }

    // An archive carries the bytes of every attachment, so each stored file is read back. A file that is missing stops a
    // backup, because an archive without it could not restore the record whole. The safety copy of a restore is not
    // strict: it leaves out a file that is already gone, so the restore can still replace the data.
    private async Task<AttachmentBackup[]> Hydrate(
        PlanningDbContext planning,
        SnapshotReader reader,
        bool strict,
        CancellationToken ct
    )
    {
        var rows = await planning
            .Attachments.AsNoTracking()
            .Where(row => row.UserId == knowledge.UserScope)
            .OrderBy(row => row.CreatedUtc)
            .ThenBy(row => row.Id)
            .ToArrayAsync(ct);
        var whole = new List<AttachmentBackup>(rows.Length);
        foreach (var row in rows)
        {
            var bytes = await store.Get(row.StorageKey, ct);
            if (bytes == null)
            {
                if (strict)
                {
                    throw new ApiErrorException("attachment_unavailable", 503);
                }
                continue;
            }
            var file = new AttachmentBackup(
                row.Id,
                row.OwnerKind,
                row.OwnerId,
                row.FileName,
                row.ContentType,
                row.Sha256,
                bytes,
                row.CreatedUtc
            );
            reader.Count(file);
            whole.Add(file);
        }
        return [.. whole];
    }
}
