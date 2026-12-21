using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.Sync;

// Private files beside the Google grant. Writes replace each file atomically under one lock.
internal sealed class MailStore(string? directory)
{
    public const int NotificationLimit = 100;
    private const string FileName = "gmail.json";
    private const string NotificationFile = "notifications.json";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    // One lock for each folder, because a store is created for each request and the files are shared.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lock> Gates = new();
    private readonly Lock gate = Gates.GetOrAdd(directory ?? "", _ => new Lock());

    private bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(directory)
        && Path.IsPathFullyQualified(directory)
        && Directory.Exists(directory);

    public MailState Read()
    {
        lock (gate)
        {
            return Load(FileName, new MailState());
        }
    }

    public MailState Update(Func<MailState, MailState> change)
    {
        lock (gate)
        {
            var next = change(Load(FileName, new MailState()));
            Save(FileName, next);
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
            Save(NotificationFile, current.Prepend(receipt).Take(NotificationLimit).ToArray());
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
                Save(NotificationFile, items);
            }
        }
    }

    private MailNotificationDto[] LoadNotifications()
    {
        var items = Load<MailNotificationDto[]>(NotificationFile, []);
        if (items.Length > NotificationLimit || items.Any(item => !MailRules.ValidNotification(item)))
        {
            throw Unavailable();
        }
        return items;
    }

    private T Load<T>(string fileName, T empty)
        where T : class
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return empty;
        }
        var target = Path.Combine(directory!, fileName);
        try
        {
            if (File.GetUnixFileMode(target) != Private || File.ResolveLinkTarget(target, false) != null)
            {
                throw Unavailable();
            }
            using var input = File.OpenRead(target);
            if (fileName == NotificationFile && input.Length > 512 * 1024)
            {
                throw Unavailable();
            }
            return JsonSerializer.Deserialize<T>(input) ?? throw Unavailable();
        }
        catch (FileNotFoundException)
        {
            return empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw Unavailable();
        }
    }

    private void Save<T>(string fileName, T state)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw Unavailable();
        }
        var target = Path.Combine(directory!, fileName);
        var temporary = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            try
            {
                using (
                    var file = new FileStream(
                        temporary,
                        new FileStreamOptions
                        {
                            Mode = FileMode.CreateNew,
                            Access = FileAccess.Write,
                            Share = FileShare.None,
                            UnixCreateMode = Private,
                        }
                    )
                )
                {
                    JsonSerializer.Serialize(file, state);
                    file.Flush(flushToDisk: true);
                }
                File.Move(temporary, target, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Unavailable();
        }
    }

    private static ApiErrorException Unavailable() => new("mail_unavailable", 503);
}
