using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// Removes a member's archives, including any safety copies, when the owner removes them.
internal sealed class BackupEraser(IObjectStore store) : IUserDataEraser
{
    public string Module => "backups";

    public async Task Erase(Guid userId, CancellationToken ct)
    {
        if (!UserRoles.IsOwner(userId))
        {
            await store.DeletePrefix(BackupKeys.Prefix(userId), ct);
        }
    }
}
