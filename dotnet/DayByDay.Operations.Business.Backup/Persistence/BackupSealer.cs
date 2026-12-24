using System.Data.Common;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// The stored archives of a user hold the text of their questions. An archive has a key of its own, sealed with the
// installation key, so it stays readable when the user changes theirs. Only the archives from before a first key are plain.
// The store takes no part in the transaction. An archive that is encrypted while the key is not saved in the end opens the
// same way.
internal sealed class BackupSealer(IObjectStore store, IFileVault vault, TimeProvider clock) : IUserDataSealer
{
    public string Module => "backups";

    public Task Seal(
        Guid userId,
        UserKey? current,
        UserKey next,
        DbTransaction transaction,
        CancellationToken ct
    ) => current == null ? new BackupFiles(store, vault, userId, clock).SealAll(ct) : Task.CompletedTask;
}
