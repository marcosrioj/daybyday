using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Sync;

// One user's Gmail state and notifications, two private documents in the database. Writes replace a whole document
// under one lock for the user.
internal sealed class MailStore(IUserDocuments documents, Guid userId)
{
    public const int NotificationLimit = 100;
    internal const string StateName = "gmail";
    private const string NotificationName = "notifications";

    // One lock for each user, because a store is created for each request and the documents are shared.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, Lock> Gates = new();
    private readonly Lock gate = Gates.GetOrAdd(userId, _ => new Lock());

    public MailState Read()
    {
        lock (gate)
        {
            return Load(StateName, new MailState());
        }
    }

    public MailState Update(Func<MailState, MailState> change)
    {
        lock (gate)
        {
            var next = change(Load(StateName, new MailState()));
            Save(StateName, next);
            return next;
        }
    }

    public MailNotificationDto[] Notifications()
    {
        lock (gate)
        {
            return LoadNotifications();
        }
    }

    public void Notify(MailNotificationDto receipt)
    {
        if (!MailRules.ValidNotification(receipt))
        {
            throw Unavailable();
        }
        lock (gate)
        {
            var current = LoadNotifications();
            if (
                current.Any(item =>
                    item.Id == receipt.Id
                    || item.Kind == receipt.Kind
                        && item.ListId == receipt.ListId
                        && item.RecordId == receipt.RecordId
                )
            )
            {
                return;
            }
            Save(NotificationName, current.Prepend(receipt).Take(NotificationLimit).ToArray());
        }
    }

    public void MarkNotificationsRead(HashSet<Guid> ids)
    {
        lock (gate)
        {
            // A new arrival after the browser opened the list must stay unread.
            var items = LoadNotifications();
            var changed = false;
            for (var i = 0; i < items.Length; i++)
            {
                if (!items[i].Read && ids.Contains(items[i].Id))
                {
                    items[i] = items[i] with { Read = true };
                    changed = true;
                }
            }
            if (changed)
            {
                Save(NotificationName, items);
            }
        }
    }

    private MailNotificationDto[] LoadNotifications()
    {
        var items = Load<MailNotificationDto[]>(NotificationName, []);
        if (items.Length > NotificationLimit || items.Any(item => !MailRules.ValidNotification(item)))
        {
            throw Unavailable();
        }
        return items;
    }

    private T Load<T>(string name, T empty)
        where T : class
    {
        var text = documents.Read(userId, name);
        if (text == null)
        {
            return empty;
        }
        // Notifications are a short list. A larger document is damaged, not a list to read.
        if (name == NotificationName && text.Length > 512 * 1024)
        {
            throw Unavailable();
        }
        try
        {
            return JsonSerializer.Deserialize<T>(text) ?? throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    private void Save<T>(string name, T state) =>
        documents.Write(userId, name, JsonSerializer.Serialize(state));

    private static ApiErrorException Unavailable() => new("mail_unavailable", 503);
}
