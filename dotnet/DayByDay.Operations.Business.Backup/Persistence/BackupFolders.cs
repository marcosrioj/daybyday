using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// The owner's archives stay in the backup folder. Each member's live in a private folder of their own beside them, so
// nobody lists, downloads or restores another person's archive. The folder name is never a backup ID.
internal static class BackupFolders
{
    private const UnixFileMode Private =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static string For(string root, Guid userId)
    {
        if (UserRoles.IsOwner(userId))
        {
            return root;
        }
        var path = Path.Combine(root, "users", userId.ToString("N"));
        if (OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(root) || !Directory.Exists(root))
        {
            return path;
        }
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "users"), Private);
            Directory.CreateDirectory(path, Private);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The storage checks then report the folder as unavailable.
        }
        return path;
    }

    public static void Remove(string root, Guid userId)
    {
        if (UserRoles.IsOwner(userId))
        {
            return;
        }
        var path = Path.Combine(root, "users", userId.ToString("N"));
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }
}
