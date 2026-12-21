using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Sync;

// The owner's mail files stay where they always were. Each member gets a private folder of their own beside them.
internal static class MailFolders
{
    private const UnixFileMode Private =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static string? For(string? root, Guid userId)
    {
        if (UserRoles.IsOwner(userId) || string.IsNullOrEmpty(root))
        {
            return root;
        }
        if (OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(root) || !Directory.Exists(root))
        {
            return null;
        }
        var path = Path.Combine(root, "users", userId.ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "users"), Private);
            Directory.CreateDirectory(path, Private);
            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Remove(string? root, Guid userId)
    {
        if (UserRoles.IsOwner(userId) || string.IsNullOrEmpty(root))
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
