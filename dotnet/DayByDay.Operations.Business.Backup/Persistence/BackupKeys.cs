namespace DayByDay.Operations.Business.Backup.Persistence;

// Where a user's archives live in the object store. Each user has a prefix of their own, so nobody lists, downloads or
// restores another person's archive, and removing an account deletes one prefix. A prefix is never a backup ID.
internal static class BackupKeys
{
    public const string Root = "backups/";

    public static string Prefix(Guid userId) => $"{Root}{userId:N}/";

    public static string Folder(Guid userId, Guid backupId) => $"{Prefix(userId)}{backupId:N}/";
}
