using System.Text.Json;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Sync;

// Finds whose mailbox a Gmail push notification is for. The owner's cursor is checked by the caller first. Each member's
// own state names the mailbox they watch. A document that cannot be read is skipped, so one broken record never hides
// the rest.
internal sealed class MailMailboxes(IUserDocuments documents)
{
    public Guid? Find(string emailAddress)
    {
        foreach (var (user, content) in documents.All(MailStore.StateName))
        {
            if (UserRoles.IsOwner(user))
            {
                continue;
            }
            try
            {
                var state = JsonSerializer.Deserialize<MailState>(content);
                if (
                    state is { HistoryId: not null, WatchEmail: not null }
                    && state.WatchEmail.Equals(emailAddress, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return user;
                }
            }
            catch (JsonException)
            {
                // Skip it.
            }
        }
        return null;
    }
}
