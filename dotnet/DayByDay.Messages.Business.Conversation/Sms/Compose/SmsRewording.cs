using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Compose;

// The words that the messages waiting for the owner's own phone have after the owner changed a choice, so that nothing goes
// out that they no longer want on it. Each stays the same message about the same thing.
internal sealed class SmsRewording(SmsStore store, SmsPolicy policy, PlannerItems items, SmsNotices notices)
{
    public sealed record Words(MessageEntry Message, string Text, bool IncludeTitle);

    // Only the messages that need other words. The caller saved the choices and saves the messages.
    public async Task<List<Words>> Find(
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route route,
        PhoneEntry phone,
        CancellationToken ct
    )
    {
        var waiting = await db
            .Dispatches.Where(row =>
                (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                && row.Destination == phone.Digest
            )
            .Join(
                db.Messages.Where(row =>
                    row.Kind == MessageEntry.Reminder || row.Kind == MessageEntry.Notification
                ),
                order => order.Id,
                message => message.Id,
                (order, message) => new { order.Key, message }
            )
            .ToArrayAsync(ct);
        var changed = new List<Words>();
        if (waiting.Length == 0)
        {
            return changed;
        }
        var zone = LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc;
        var titles = await notices.Titles(db, route, phone, ct);
        var commands = await notices.Commands(db, route, phone, ct);
        var introduce = !await store.Introduced(db, route.Line, phone.Digest, ct);
        foreach (var order in waiting)
        {
            var message = order.message;
            var thread = await db.Conversations.SingleAsync(row => row.Id == message.ConversationId, ct);
            string words;
            if (message.Kind == MessageEntry.Notification)
            {
                words = await SmsNotices.Words(
                    db,
                    key,
                    order.Key,
                    thread,
                    phone,
                    titles,
                    commands,
                    introduce,
                    ct
                );
            }
            else if (await items.Find(thread.ItemKind, thread.ItemId, ct) is { } item)
            {
                words = WordingRules.Reminder(
                    item,
                    zone,
                    titles,
                    item.Simple,
                    commands && policy.ActionsOn,
                    introduce
                );
            }
            else
            {
                // The last look before the send ends it.
                continue;
            }
            if (words != key.OpenBody(message.Id, message.Body))
            {
                changed.Add(new(message, words, titles));
            }
        }
        return changed;
    }
}
