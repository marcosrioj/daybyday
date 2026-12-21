using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// Removes a member's archives, including any safety copies, when the owner removes them.
internal sealed class BackupEraser(string root) : IUserDataEraser
{
    public string Module => "backups";

    public Task Erase(Guid userId, CancellationToken ct)
    {
        BackupFolders.Remove(root, userId);
        return Task.CompletedTask;
    }
}
