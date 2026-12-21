using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Sync;

// Finds whose mailbox a Gmail push notification is for. The owner's cursor is checked by the caller first. Each member's
// own folder names the mailbox they watch. A folder that cannot be read is skipped, so one broken file never hides the rest.
internal sealed class MailMailboxes(string? root)
{
    public Guid? Find(string emailAddress)
    {
        if (
            OperatingSystem.IsWindows()
            || string.IsNullOrEmpty(root)
            || !Directory.Exists(Path.Combine(root, "users"))
        )
        {
            return null;
        }
        foreach (var folder in Directory.EnumerateDirectories(Path.Combine(root, "users")))
        {
            if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out var user) || UserRoles.IsOwner(user))
            {
                continue;
            }
            try
            {
                var state = new MailStore(folder).Read();
                if (
                    state.HistoryId != null
                    && state.WatchEmail != null
                    && state.WatchEmail.Equals(emailAddress, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return user;
                }
            }
            catch (Exception error)
                when (error
                        is IOException
                            or UnauthorizedAccessException
                            or Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException
                )
            {
                // Skip it.
            }
        }
        return null;
    }
}
