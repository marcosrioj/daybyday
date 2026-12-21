using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Sync;

// Removes a member's mail state and notifications when the owner removes them. Their mailbox in Gmail is untouched.
internal sealed class MailEraser(string? root) : IUserDataEraser
{
    public string Module => "mail";

    public Task Erase(Guid userId, CancellationToken ct)
    {
        MailFolders.Remove(root, userId);
        return Task.CompletedTask;
    }
}
