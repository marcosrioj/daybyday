using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// Removes a user's archives, including any safety copies, when that user is removed.
internal sealed class BackupEraser(IObjectStore store) : IUserDataEraser
{
    public string Module => "backups";

    public Task Erase(Guid userId, CancellationToken ct) => store.DeletePrefix(BackupKeys.Prefix(userId), ct);
}
