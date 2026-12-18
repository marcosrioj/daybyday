using DayByDay.Security.Common.Domain;
using DayByDay.Models.Security.Notifications;
using MediatR;

namespace DayByDay.Security.Business.Session.Notifications;

public sealed class VaultUnlockNotifier(IPublisher publisher, Vault vault)
{
    public async Task Notify(CancellationToken ct)
    {
        try
        {
            await publisher.Publish(new VaultUnlockedNotification(), ct);
        }
        catch
        {
            // Never leave an unlocked generation without an issued session cookie.
            vault.Lock();
            throw;
        }
    }
}
